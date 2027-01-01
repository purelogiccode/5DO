using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace FiveDo.Host.Netplay;

/// <summary>
/// A datagram transport used by a lockstep session.
/// </summary>
public interface INetplayTransport : IDisposable
{
    /// <summary>Gets a value indicating whether a remote endpoint is known.</summary>
    bool HasRemote { get; }

    /// <summary>Sends one datagram to the remote endpoint.</summary>
    /// <param name="packet">Complete protocol packet.</param>
    void Send(ReadOnlySpan<byte> packet);

    /// <summary>Receives one datagram when one is already queued.</summary>
    /// <param name="destination">Destination buffer.</param>
    /// <param name="length">Received payload length.</param>
    /// <returns><see langword="true"/> when a datagram was received.</returns>
    bool TryReceive(Span<byte> destination, out int length);
}

/// <summary>
/// A host-star transport that can address several player or spectator leaves and report
/// which slot sent each datagram.
/// </summary>
public interface IMultiPeerNetplayTransport : INetplayTransport
{
    /// <summary>Gets the currently known remote slots.</summary>
    IReadOnlyList<byte> Peers { get; }

    /// <summary>Sends one datagram to a specific logical peer slot.</summary>
    /// <param name="playerSlot">Destination player or encoded spectator slot.</param>
    /// <param name="packet">Complete protocol packet.</param>
    void SendTo(byte playerSlot, ReadOnlySpan<byte> packet);

    /// <summary>Receives one datagram and reports its source slot.</summary>
    /// <param name="destination">Destination buffer.</param>
    /// <param name="length">Received payload length.</param>
    /// <param name="sourceSlot">Source player or encoded spectator slot.</param>
    /// <returns><see langword="true"/> when a datagram was received.</returns>
    bool TryReceiveFrom(Span<byte> destination, out int length, out byte sourceSlot);
}

/// <summary>
/// A UDP transport for direct-IP netplay. The hosting peer learns the joining peer's
/// endpoint from the first handshake datagram; the joining peer starts with it.
/// </summary>
public sealed class UdpNetplayTransport : INetplayTransport
{
    internal delegate bool NewRemotePacketValidator(ReadOnlySpan<byte> packet);

    private readonly Socket _socket;
    private IPEndPoint? _remote;
    private NewRemotePacketValidator? _newRemoteValidator;

    /// <summary>Initializes a new UDP transport.</summary>
    /// <param name="localPort">Local port to bind. Zero selects an ephemeral port.</param>
    /// <param name="remote">
    /// Remote endpoint for a joining peer, or <see langword="null"/> for a hosting peer.
    /// </param>
    /// <param name="bindAddress">
    /// Address to bind. Defaults to the IPv4 loopback address.
    /// </param>
    public UdpNetplayTransport(int localPort, IPEndPoint? remote = null, IPAddress? bindAddress = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(localPort);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localPort, ushort.MaxValue);
        bindAddress ??= IPAddress.Loopback;
        _remote = remote;
        if (_remote is null)
        {
            _newRemoteValidator = LooksLikeNetplayPacket;
        }

        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            _socket.Bind(new IPEndPoint(bindAddress, localPort));
            _socket.ReceiveBufferSize = 64 * 1024;
            _socket.SendBufferSize = 64 * 1024;
        }
        catch
        {
            _socket.Dispose();
            throw;
        }
    }

    /// <summary>Gets the local endpoint the transport is bound to.</summary>
    public IPEndPoint LocalEndPoint => (IPEndPoint)_socket.LocalEndPoint!;

    /// <summary>Gets the remote endpoint, when one has been learned.</summary>
    public IPEndPoint? RemoteEndPoint => _remote;

    /// <inheritdoc />
    public bool HasRemote => _remote is not null;

    internal void SetNewRemoteValidator(NewRemotePacketValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        if (_remote is not null)
        {
            return;
        }

        _newRemoteValidator = validator;
    }

    private static bool LooksLikeNetplayPacket(ReadOnlySpan<byte> packet)
    {
        if (packet.Length >= 6 && packet[..4].SequenceEqual("5DNH"u8))
        {
            return true;
        }

        return packet.Length >= 8
            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(packet) == 0x504E4435u;
    }

    /// <inheritdoc />
    public void Send(ReadOnlySpan<byte> packet)
    {
        if (_remote is null)
        {
            throw new InvalidOperationException("The remote netplay endpoint is not known yet.");
        }

        try
        {
            _socket.SendTo(packet, _remote);
        }
        catch (SocketException)
        {
            // A firewall or route change can reject a datagram (for example EACCES on a
            // hard blackhole). UDP is best-effort; the session notices the missing peer
            // and reconnects instead of aborting emulation.
        }
        catch (ObjectDisposedException)
        {
            // Shutdown race.
        }
    }

    /// <inheritdoc />
    public bool TryReceive(Span<byte> destination, out int length)
    {
        length = 0;
        try
        {
            if (!_socket.Poll(0, SelectMode.SelectRead))
            {
                return false;
            }
        }
        catch (SocketException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        try
        {
            length = _socket.ReceiveFrom(destination, ref from);
        }
        catch (SocketException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        if (length <= 0 || from is not IPEndPoint endpoint)
        {
            return false;
        }

        if (_remote is null)
        {
            if (_newRemoteValidator is not null && !_newRemoteValidator(destination[..length]))
            {
                length = 0;
                return false;
            }

            _remote = endpoint;
        }
        else if (!EndpointsEqual(_remote, endpoint))
        {
            return false;
        }

        return true;
    }

    private static bool EndpointsEqual(IPEndPoint left, IPEndPoint right)
    {
        return left.Port == right.Port && left.Address.Equals(right.Address);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _socket.Dispose();
    }
}
