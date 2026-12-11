using System;
using System.Net.Sockets;
using FiveDo.Host.Netplay;
using FiveDo.Input;

namespace FiveDo.Tests.Netplay;

/// <summary>
/// Covers NET-02 desktop resilience when the OS rejects or closes the network path.
/// </summary>
public sealed class NetplayResilienceTests
{
    [Fact]
    public void Session_IgnoresTransientSendFailures()
    {
        var transport = new FaultyNetplayTransport
        {
            SendFailuresRemaining = 1,
        };
        using var session = CreateSession(transport);

        Assert.True(session.StartNegotiated());
        Assert.False(session.Step());

        Assert.Equal(NetplaySessionState.TimedOut, session.State);
        Assert.Contains("Timed out", session.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Session_IgnoresTransientReceiveFailures()
    {
        var transport = new FaultyNetplayTransport
        {
            FailReceive = true,
        };
        using var session = CreateSession(transport);

        Assert.True(session.StartNegotiated());
        Assert.False(session.Step());

        Assert.Equal(NetplaySessionState.TimedOut, session.State);
        Assert.Contains("Timed out", session.FailureMessage, StringComparison.Ordinal);
    }

    private static LockstepSession CreateSession(FaultyNetplayTransport transport)
    {
        return new LockstepSession(
            transport,
            new NetplayOptions
            {
                Role = NetplayRole.Host,
                InputDelayFrames = 2,
                SessionId = 0x5D0_0000_0000_0002,
                ContentHash = 0x1234_5678_9ABC_DEF0,
                FirstFrame = 0,
                StepTimeout = TimeSpan.FromMilliseconds(150),
            },
            _ => ControllerState.Empty);
    }

    private sealed class FaultyNetplayTransport : INetplayTransport
    {
        public int SendFailuresRemaining { get; set; }

        public bool FailReceive { get; set; }

        public bool HasRemote => true;

        public void Send(ReadOnlySpan<byte> packet)
        {
            if (SendFailuresRemaining > 0)
            {
                SendFailuresRemaining--;
                throw new SocketException((int)SocketError.AccessDenied);
            }
        }

        public bool TryReceive(Span<byte> destination, out int length)
        {
            length = 0;
            if (FailReceive)
            {
                throw new SocketException((int)SocketError.ConnectionReset);
            }

            return false;
        }

        public void Dispose()
        {
        }
    }
}
