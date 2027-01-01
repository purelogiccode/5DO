using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using FiveDo.Machine;

namespace FiveDo.Host.Debugging;

/// <summary>
/// A minimal opt-in GDB Remote Serial Protocol server for the ARM60 core.
/// </summary>
/// <remarks>
/// <para>
/// The stub binds to the loopback interface only. It exposes the ARM60 general registers
/// (r0-r15 and CPSR), CPU-visible memory, execution breakpoints, and single-step/continue
/// control to <c>gdb-multiarch</c>. The 3DO ARM60 byte order is big-endian.
/// </para>
/// <para>
/// While the stub is installed on the frame loop, its per-instruction hook makes the
/// machine use the interpreter path. This is a deliberate JIT fallback: compiled blocks
/// bypass the per-instruction hook and could otherwise miss breakpoints. The normal
/// no-debugger path keeps the configured JIT backend.
/// </para>
/// </remarks>
public sealed class ArmGdbStub : IDisposable
{
    /// <summary>The default loopback TCP port for the GDB stub.</summary>
    public const int DefaultPort = 1234;

    private const int PacketSize = 0x4000;
    private const int MaxIncomingPacketLength = 0x10000;
    private const int MaxMemoryReadBytes = 0x2000;
    private const int MaxMemoryWriteBytes = 0x4000;
    private const string TargetXml =
        """
        <?xml version="1.0"?>
        <!DOCTYPE target SYSTEM "gdb-target.dtd">
        <target version="1.0">
          <architecture>arm</architecture>
          <feature name="org.gnu.gdb.arm.core">
            <reg name="r0" bitsize="32" type="uint32"/>
            <reg name="r1" bitsize="32" type="uint32"/>
            <reg name="r2" bitsize="32" type="uint32"/>
            <reg name="r3" bitsize="32" type="uint32"/>
            <reg name="r4" bitsize="32" type="uint32"/>
            <reg name="r5" bitsize="32" type="uint32"/>
            <reg name="r6" bitsize="32" type="uint32"/>
            <reg name="r7" bitsize="32" type="uint32"/>
            <reg name="r8" bitsize="32" type="uint32"/>
            <reg name="r9" bitsize="32" type="uint32"/>
            <reg name="r10" bitsize="32" type="uint32"/>
            <reg name="r11" bitsize="32" type="uint32"/>
            <reg name="r12" bitsize="32" type="uint32"/>
            <reg name="sp" bitsize="32" type="data_ptr"/>
            <reg name="lr" bitsize="32" type="code_ptr"/>
            <reg name="pc" bitsize="32" type="code_ptr"/>
            <reg name="cpsr" bitsize="32" type="uint32" regnum="25"/>
          </feature>
        </target>
        """;

    private readonly FiveDoMachine _machine;
    private readonly object _gate = new();
    private readonly HashSet<uint> _breakpoints = [];
    private readonly Action<uint, uint, uint> _instructionHook;
    private TcpListener? _listener;
    private Thread? _thread;
    private TcpClient? _client;
    private string? _lastSentPacket;
    private volatile bool _clientAttached;
    private bool _clientConnected;
    private bool _haltRequested;
    private bool _interruptRequested;
    private bool _threadHalted;
    private bool _awaitingStopReply;
    private bool _stepNeedsInstruction;
    private ResumeMode _runMode = ResumeMode.Continue;
    private int _stopSignal = 5;
    private int _port;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ArmGdbStub"/> class.</summary>
    /// <param name="machine">Machine whose ARM60 core and memory are exposed.</param>
    public ArmGdbStub(FiveDoMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        _instructionHook = BeforeInstruction;
    }

    /// <summary>Gets the machine exposed by the stub.</summary>
    public FiveDoMachine Machine => _machine;

    /// <summary>Gets the loopback port the stub is listening on, or zero before <see cref="Start"/>.</summary>
    public int Port => _port;

    /// <summary>Gets the loopback endpoint the stub is listening on.</summary>
    public string Endpoint => $"127.0.0.1:{_port}";

    /// <summary>Gets a value indicating whether a GDB client is currently connected.</summary>
    public bool IsClientConnected => _clientAttached;

    /// <summary>Gets a value indicating whether the emulation thread is stopped inside the stub.</summary>
    public bool IsTargetHalted
    {
        get
        {
            lock (_gate)
            {
                return _threadHalted && _clientConnected && !_stopping;
            }
        }
    }

    /// <summary>Gets a value indicating whether the stub has been stopped and cannot be restarted.</summary>
    public bool IsStopped => _stopping;

    /// <summary>
    /// Gets the per-instruction callback passed to <see cref="FiveDoMachine.RunFrame(bool, Action{uint, uint, uint}?)"/>.
    /// </summary>
    public Action<uint, uint, uint> InstructionHook => _instructionHook;

    /// <summary>Starts listening for a GDB client on the loopback interface.</summary>
    /// <param name="port">TCP port, or zero to let the OS choose an ephemeral port.</param>
    /// <exception cref="ObjectDisposedException">Thrown after the stub has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the port is outside 0-65535.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the stub is already started.</exception>
    /// <exception cref="SocketException">Thrown when the loopback port cannot be bound.</exception>
    public void Start(int port = DefaultPort)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "The GDB port must be between 0 and 65535.");
        }

        lock (_gate)
        {
            if (_listener is not null || _thread is not null)
            {
                throw new InvalidOperationException("The GDB stub is already started.");
            }

            if (_stopping)
            {
                throw new InvalidOperationException("A stopped GDB stub cannot be restarted.");
            }

            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start(1);
            _listener = listener;
            _port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _thread = new Thread(() => AcceptLoop(listener))
            {
                IsBackground = true,
                Name = "3DO GDB stub",
            };
            _thread.Start();
        }
    }

    /// <summary>Waits until a GDB client connects, or the stub stops.</summary>
    /// <param name="timeout">Optional maximum wait; null waits indefinitely.</param>
    /// <returns><see langword="true"/> when a client connected; otherwise false.</returns>
    public bool WaitForClient(TimeSpan? timeout = null)
    {
        long deadline = timeout is { } wait
            ? Environment.TickCount64 + Math.Max(0, (long)Math.Ceiling(wait.TotalMilliseconds))
            : long.MaxValue;
        lock (_gate)
        {
            while (!_clientConnected && !_stopping)
            {
                if (timeout is null)
                {
                    Monitor.Wait(_gate);
                    continue;
                }

                long remaining = deadline - Environment.TickCount64;
                if (remaining <= 0)
                {
                    return false;
                }

                Monitor.Wait(_gate, (int)Math.Min(remaining, int.MaxValue));
            }

            return _clientConnected && !_stopping;
        }
    }

    /// <summary>Stops listening, disconnects the client, and unblocks any paused emulation.</summary>
    public void Stop()
    {
        TcpListener? listener;
        TcpClient? client;
        Thread? thread;
        lock (_gate)
        {
            _stopping = true;
            listener = _listener;
            _listener = null;
            client = _client;
            _client = null;
            thread = _thread;
            _thread = null;
            DetachClientLocked();
            Monitor.PulseAll(_gate);
        }

        try
        {
            listener?.Stop();
        }
        catch (SocketException)
        {
        }

        try
        {
            client?.Close();
        }
        catch (SocketException)
        {
        }

        if (thread is not null && thread != Thread.CurrentThread)
        {
            _ = thread.Join(TimeSpan.FromSeconds(2));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
    }

    /// <summary>
    /// Called on the emulation thread before each ARM instruction. Blocks while the stub
    /// is stopped at a breakpoint, single-step completion, or attach/interrupt stop.
    /// </summary>
    /// <param name="pc">Address of the instruction about to execute.</param>
    /// <param name="cpsr">Current CPSR value (unused; observed for diagnostics).</param>
    /// <param name="instruction">Instruction word (unused; observed for diagnostics).</param>
    public void BeforeInstruction(uint pc, uint cpsr, uint instruction)
    {
        _ = cpsr;
        _ = instruction;
        if (!_clientAttached)
        {
            return;
        }

        lock (_gate)
        {
            if (!_clientConnected || _stopping)
            {
                return;
            }

            if (_haltRequested)
            {
                _haltRequested = false;
                bool interrupted = _interruptRequested;
                _interruptRequested = false;
                StopEmulationThreadLocked(interrupted ? 2 : 5);
                return;
            }

            if (_runMode == ResumeMode.Step)
            {
                if (_stepNeedsInstruction)
                {
                    _stepNeedsInstruction = false;
                    return;
                }

                StopEmulationThreadLocked(5);
                return;
            }

            if (_runMode == ResumeMode.Continue
                && _breakpoints.Count > 0
                && _breakpoints.Contains(pc))
            {
                StopEmulationThreadLocked(5);
            }
        }
    }

    private void StopEmulationThreadLocked(int signal)
    {
        _runMode = ResumeMode.Stopped;
        _stopSignal = signal;
        _threadHalted = true;
        Monitor.PulseAll(_gate);
        while (_threadHalted && _clientConnected && !_stopping)
        {
            Monitor.Wait(_gate);
        }

        _threadHalted = false;
    }

    private void AcceptLoop(TcpListener listener)
    {
        while (true)
        {
            lock (_gate)
            {
                if (_stopping)
                {
                    return;
                }
            }

            TcpClient client;
            try
            {
                if (!listener.Pending())
                {
                    Thread.Sleep(10);
                    continue;
                }

                client = listener.AcceptTcpClient();
            }
            catch (InvalidOperationException)
            {
                return;
            }
            catch (SocketException)
            {
                lock (_gate)
                {
                    if (_stopping)
                    {
                        return;
                    }
                }

                continue;
            }

            try
            {
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                lock (_gate)
                {
                    if (_stopping)
                    {
                        client.Dispose();
                        return;
                    }

                    _client = client;
                    _breakpoints.Clear();
                    _clientConnected = true;
                    _clientAttached = true;
                    _haltRequested = true;
                    _interruptRequested = false;
                    _threadHalted = false;
                    _awaitingStopReply = false;
                    _stepNeedsInstruction = false;
                    _runMode = ResumeMode.Continue;
                    _stopSignal = 5;
                    Monitor.PulseAll(_gate);
                }

                ServeClient(client, stream);
            }
            catch (IOException)
            {
            }
            catch (SocketException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_client, client))
                    {
                        _client = null;
                    }

                    DetachClientLocked();
                    Monitor.PulseAll(_gate);
                }

                try
                {
                    client.Close();
                }
                catch (SocketException)
                {
                }
            }
        }
    }

    private void ServeClient(TcpClient client, NetworkStream stream)
    {
        _lastSentPacket = null;
        while (true)
        {
            string? stopReply = null;
            lock (_gate)
            {
                if (_stopping || !_clientConnected)
                {
                    return;
                }

                if (_awaitingStopReply && _threadHalted)
                {
                    _awaitingStopReply = false;
                    stopReply = FormatStopReplyLocked();
                }
            }

            if (stopReply is not null)
            {
                SendPacket(stream, stopReply);
                continue;
            }

            if (!client.Client.Poll(0, SelectMode.SelectRead))
            {
                lock (_gate)
                {
                    if (_stopping || !_clientConnected)
                    {
                        return;
                    }

                    if (!_awaitingStopReply || !_threadHalted)
                    {
                        Monitor.Wait(_gate, 5);
                    }
                }

                continue;
            }

            int value;
            try
            {
                value = stream.ReadByte();
            }
            catch (IOException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (value < 0)
            {
                return;
            }

            switch ((byte)value)
            {
                case (byte)'+':
                    break;
                case (byte)'-':
                    if (_lastSentPacket is not null)
                    {
                        WriteRaw(stream, _lastSentPacket);
                    }

                    break;
                case 0x03:
                    RequestInterrupt();
                    break;
                case (byte)'$':
                    if (!ReadAndHandlePacket(stream))
                    {
                        return;
                    }

                    break;
            }
        }
    }

    private bool ReadAndHandlePacket(NetworkStream stream)
    {
        var decoded = new StringBuilder();
        byte checksum = 0;
        var escape = false;
        var length = 0;
        while (true)
        {
            int next = stream.ReadByte();
            if (next < 0)
            {
                return false;
            }

            byte value = (byte)next;
            if (!escape && value == (byte)'#')
            {
                break;
            }

            checksum = unchecked((byte)(checksum + value));
            if (escape)
            {
                decoded.Append((char)(value ^ 0x20));
                escape = false;
            }
            else if (value == (byte)'}')
            {
                escape = true;
            }
            else
            {
                decoded.Append((char)value);
            }

            if (++length > MaxIncomingPacketLength)
            {
                return false;
            }
        }

        int high = stream.ReadByte();
        int low = stream.ReadByte();
        if (high < 0 || low < 0)
        {
            return false;
        }

        if (!GdbProtocol.TryParseHexByte((char)high, (char)low, out byte transmitted)
            || transmitted != checksum)
        {
            WriteRaw(stream, "-");
            return true;
        }

        WriteRaw(stream, "+");
        return HandlePacket(decoded.ToString(), stream);
    }

    private void RequestInterrupt()
    {
        lock (_gate)
        {
            if (!_threadHalted && _clientConnected && !_stopping)
            {
                _interruptRequested = true;
                _haltRequested = true;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private void DetachClientLocked()
    {
        _clientConnected = false;
        _clientAttached = false;
        _haltRequested = false;
        _interruptRequested = false;
        _threadHalted = false;
        _awaitingStopReply = false;
        _stepNeedsInstruction = false;
        _runMode = ResumeMode.Continue;
        _breakpoints.Clear();
    }

    private string FormatStopReplyLocked()
    {
        return $"S{_stopSignal:x2}";
    }

    private bool WaitForTargetHalted()
    {
        lock (_gate)
        {
            while (!_threadHalted && _clientConnected && !_stopping)
            {
                Monitor.Wait(_gate);
            }

            return _threadHalted && _clientConnected && !_stopping;
        }
    }

    private bool HandlePacket(string payload, NetworkStream stream)
    {
        if (payload.Length == 0)
        {
            SendPacket(stream, string.Empty);
            return true;
        }

        if (string.Equals(payload, "?", StringComparison.Ordinal))
        {
            if (WaitForTargetHalted())
            {
                string reply;
                lock (_gate)
                {
                    reply = FormatStopReplyLocked();
                }

                SendPacket(stream, reply);
            }

            return true;
        }

        if (string.Equals(payload, "!", StringComparison.Ordinal))
        {
            SendPacket(stream, "OK");
            return true;
        }

        if (payload.StartsWith("qSupported", StringComparison.Ordinal))
        {
            SendPacket(
                stream,
                $"PacketSize={PacketSize:x};qXfer:features:read+;vContSupported+");
            return true;
        }

        if (payload.StartsWith("qXfer:features:read:", StringComparison.Ordinal))
        {
            HandleFeatureRead(payload, stream);
            return true;
        }

        if (string.Equals(payload, "qAttached", StringComparison.Ordinal))
        {
            SendPacket(stream, "1");
            return true;
        }

        if (string.Equals(payload, "qC", StringComparison.Ordinal))
        {
            SendPacket(stream, "QC1");
            return true;
        }

        if (string.Equals(payload, "qfThreadInfo", StringComparison.Ordinal))
        {
            SendPacket(stream, "m1");
            return true;
        }

        if (string.Equals(payload, "qsThreadInfo", StringComparison.Ordinal))
        {
            SendPacket(stream, "l");
            return true;
        }

        if (payload.StartsWith("qOffsets", StringComparison.Ordinal))
        {
            SendPacket(stream, "Text=0;Data=0;Bss=0");
            return true;
        }

        if (payload.StartsWith("qSymbol:", StringComparison.Ordinal))
        {
            SendPacket(stream, "OK");
            return true;
        }

        if (payload.StartsWith("qTStatus", StringComparison.Ordinal)
            || payload.StartsWith("QStartNoAckMode", StringComparison.Ordinal)
            || payload.StartsWith("qRcmd", StringComparison.Ordinal))
        {
            SendPacket(stream, string.Empty);
            return true;
        }

        if (payload.StartsWith("vCont?", StringComparison.Ordinal))
        {
            SendPacket(stream, "vCont;c;s");
            return true;
        }

        if (payload.StartsWith("vCont;", StringComparison.Ordinal))
        {
            HandleVCont(payload, stream);
            return true;
        }

        if (string.Equals(payload, "vMustReplyEmpty", StringComparison.Ordinal))
        {
            SendPacket(stream, string.Empty);
            return true;
        }

        if (payload[0] == 'g' && payload.Length == 1)
        {
            HandleReadAllRegisters(stream);
            return true;
        }

        if (payload[0] == 'G')
        {
            HandleWriteAllRegisters(payload, stream);
            return true;
        }

        if (payload[0] == 'p')
        {
            HandleReadRegister(payload, stream);
            return true;
        }

        if (payload[0] == 'P')
        {
            HandleWriteRegister(payload, stream);
            return true;
        }

        if (payload[0] == 'm')
        {
            HandleReadMemory(payload, stream);
            return true;
        }

        if (payload[0] == 'M')
        {
            HandleWriteMemory(payload, stream);
            return true;
        }

        if (payload[0] == 'X')
        {
            HandleWriteMemoryBinary(payload, stream);
            return true;
        }

        if (payload[0] is 'Z' or 'z')
        {
            HandleBreakpoint(payload, stream);
            return true;
        }

        if (payload[0] is 'c' or 's')
        {
            HandleContinueOrStep(payload, stream);
            return true;
        }

        if (payload[0] is 'C' or 'S')
        {
            HandleLegacySignalResume(payload, stream);
            return true;
        }

        if (payload[0] is 'H' or 'T')
        {
            SendPacket(stream, "OK");
            return true;
        }

        if (string.Equals(payload, "D", StringComparison.Ordinal))
        {
            SendPacket(stream, "OK");
            lock (_gate)
            {
                DetachClientLocked();
                Monitor.PulseAll(_gate);
            }

            return false;
        }

        if (string.Equals(payload, "k", StringComparison.Ordinal))
        {
            lock (_gate)
            {
                DetachClientLocked();
                Monitor.PulseAll(_gate);
            }

            return false;
        }

        SendPacket(stream, string.Empty);
        return true;
    }

    private void HandleFeatureRead(string payload, NetworkStream stream)
    {
        const string prefix = "qXfer:features:read:";
        string rest = payload[prefix.Length..];
        int colon = rest.LastIndexOf(':');
        if (colon < 0)
        {
            SendPacket(stream, "E00");
            return;
        }

        string annex = rest[..colon];
        string range = rest[(colon + 1)..];
        int comma = range.IndexOf(',');
        if (!string.Equals(annex, "target.xml", StringComparison.Ordinal)
            || comma < 0
            || !GdbProtocol.TryParseUInt32(range[..comma], out uint offset)
            || !GdbProtocol.TryParseUInt32(range[(comma + 1)..], out uint length))
        {
            SendPacket(stream, "E00");
            return;
        }

        if (offset > TargetXml.Length)
        {
            SendPacket(stream, "E00");
            return;
        }

        int start = (int)offset;
        int count = (int)Math.Min(length, (uint)(TargetXml.Length - start));
        string data = TargetXml.Substring(start, count);
        char prefixChar = start + count >= TargetXml.Length ? 'l' : 'm';
        SendPacket(stream, prefixChar + data);
    }

    private void HandleReadAllRegisters(NetworkStream stream)
    {
        if (!WaitForTargetHalted())
        {
            return;
        }

        var builder = new StringBuilder(17 * 8);
        for (var index = 0; index < 16; index++)
        {
            builder.Append(GdbProtocol.FormatUInt32(_machine.Cpu.ReadRegister(index)));
        }

        builder.Append(GdbProtocol.FormatUInt32(_machine.Cpu.Cpsr));
        SendPacket(stream, builder.ToString());
    }

    private void HandleWriteAllRegisters(string payload, NetworkStream stream)
    {
        if (!WaitForTargetHalted())
        {
            return;
        }

        string data = payload[1..];
        if (data.Length < 17 * 8)
        {
            SendPacket(stream, "E01");
            return;
        }

        Span<uint> values = stackalloc uint[17];
        for (var index = 0; index < values.Length; index++)
        {
            if (!GdbProtocol.TryParseUInt32(data.Substring(index * 8, 8), out values[index]))
            {
                SendPacket(stream, "E01");
                return;
            }
        }

        for (var index = 0; index < 16; index++)
        {
            _machine.Cpu.WriteRegister(index, values[index]);
        }

        _machine.Cpu.Cpsr = values[16];
        SendPacket(stream, "OK");
    }

    private void HandleReadRegister(string payload, NetworkStream stream)
    {
        if (!GdbProtocol.TryParseUInt32(payload[1..], out uint register)
            || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        uint value;
        if (register <= 15)
        {
            value = _machine.Cpu.ReadRegister((int)register);
        }
        else if (register == 25)
        {
            value = _machine.Cpu.Cpsr;
        }
        else
        {
            SendPacket(stream, "E01");
            return;
        }

        SendPacket(stream, GdbProtocol.FormatUInt32(value));
    }

    private void HandleWriteRegister(string payload, NetworkStream stream)
    {
        int equals = payload.IndexOf('=');
        if (equals < 0
            || !GdbProtocol.TryParseUInt32(payload[1..equals], out uint register)
            || !GdbProtocol.TryParseUInt32(payload[(equals + 1)..], out uint value)
            || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        if (register <= 15)
        {
            _machine.Cpu.WriteRegister((int)register, value);
        }
        else if (register == 25)
        {
            _machine.Cpu.Cpsr = value;
        }
        else
        {
            SendPacket(stream, "E01");
            return;
        }

        SendPacket(stream, "OK");
    }

    private void HandleReadMemory(string payload, NetworkStream stream)
    {
        int comma = payload.IndexOf(',');
        if (comma < 0
            || !GdbProtocol.TryParseUInt32(payload[1..comma], out uint address)
            || !GdbProtocol.TryParseUInt32(payload[(comma + 1)..], out uint length)
            || length > MaxMemoryReadBytes
            || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        if (length > 0 && address > uint.MaxValue - (length - 1))
        {
            SendPacket(stream, "E01");
            return;
        }

        var builder = new StringBuilder((int)length * 2);
        for (uint i = 0; i < length; i++)
        {
            builder.Append(GdbProtocol.FormatByte(_machine.Memory.Bus.Read8(address + i)));
        }

        SendPacket(stream, builder.ToString());
    }

    private void HandleWriteMemory(string payload, NetworkStream stream)
    {
        int comma = payload.IndexOf(',');
        int colon = payload.IndexOf(':', comma + 1);
        if (comma < 0
            || colon < 0
            || !GdbProtocol.TryParseUInt32(payload[1..comma], out uint address)
            || !GdbProtocol.TryParseUInt32(payload[(comma + 1)..colon], out uint length)
            || length > MaxMemoryWriteBytes
            || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        string data = payload[(colon + 1)..];
        if (data.Length != (int)length * 2 || !GdbProtocol.TryDecodeHex(data, out byte[] bytes))
        {
            SendPacket(stream, "E01");
            return;
        }

        if (length > 0 && address > uint.MaxValue - (length - 1))
        {
            SendPacket(stream, "E01");
            return;
        }

        for (var i = 0; i < bytes.Length; i++)
        {
            _machine.Memory.Bus.Write8(address + (uint)i, bytes[i]);
        }

        SendPacket(stream, "OK");
    }

    private void HandleWriteMemoryBinary(string payload, NetworkStream stream)
    {
        int comma = payload.IndexOf(',');
        int colon = payload.IndexOf(':', comma + 1);
        if (comma < 0
            || colon < 0
            || !GdbProtocol.TryParseUInt32(payload[1..comma], out uint address)
            || !GdbProtocol.TryParseUInt32(payload[(comma + 1)..colon], out uint length)
            || length > MaxMemoryWriteBytes
            || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        string data = payload[(colon + 1)..];
        if (data.Length != (int)length
            || (length > 0 && address > uint.MaxValue - (length - 1)))
        {
            SendPacket(stream, "E01");
            return;
        }

        for (var i = 0; i < data.Length; i++)
        {
            _machine.Memory.Bus.Write8(address + (uint)i, (byte)data[i]);
        }

        SendPacket(stream, "OK");
    }

    private void HandleBreakpoint(string payload, NetworkStream stream)
    {
        string[] parts = payload[1..].Split(',');
        if (parts.Length < 3 || parts[0] is not ("0" or "1"))
        {
            SendPacket(stream, string.Empty);
            return;
        }

        if (!GdbProtocol.TryParseUInt32(parts[1], out uint address) || !WaitForTargetHalted())
        {
            SendPacket(stream, "E01");
            return;
        }

        if (payload[0] == 'Z')
        {
            _ = _breakpoints.Add(address);
        }
        else
        {
            _ = _breakpoints.Remove(address);
        }

        // Invalidate compiled blocks explicitly when breakpoints change. The frame loop
        // also runs through the interpreter while the instruction hook is installed.
        _machine.Cpu.NotifyMemoryMapChanged();
        SendPacket(stream, "OK");
    }

    private void HandleContinueOrStep(string payload, NetworkStream stream)
    {
        bool step = payload[0] == 's';
        if (payload.Length > 1)
        {
            if (!WaitForTargetHalted())
            {
                return;
            }

            if (!GdbProtocol.TryParseUInt32(payload[1..], out uint address))
            {
                SendPacket(stream, "E01");
                return;
            }

            _machine.Cpu.WriteRegister(15, address);
        }

        Resume(step);
    }

    private void HandleLegacySignalResume(string payload, NetworkStream stream)
    {
        _ = stream;
        bool step = payload[0] == 's' || payload[0] == 'S';
        int semicolon = payload.IndexOf(';');
        string addressText = semicolon < 0
            ? string.Empty
            : payload[(semicolon + 1)..];
        if (addressText.Length > 0)
        {
            if (!WaitForTargetHalted() || !GdbProtocol.TryParseUInt32(addressText, out uint address))
            {
                return;
            }

            _machine.Cpu.WriteRegister(15, address);
        }

        Resume(step);
    }

    private void HandleVCont(string payload, NetworkStream stream)
    {
        string rest = payload["vCont;".Length..];
        int separator = rest.IndexOf(';');
        string action = separator < 0 ? rest : rest[..separator];
        if (action.Length == 0)
        {
            SendPacket(stream, string.Empty);
            return;
        }

        char operation = action[0];
        if (operation == 'c')
        {
            Resume(step: false);
            return;
        }

        if (operation == 's')
        {
            Resume(step: true);
            return;
        }

        SendPacket(stream, string.Empty);
    }

    private void Resume(bool step)
    {
        lock (_gate)
        {
            _haltRequested = false;
            _interruptRequested = false;
            _awaitingStopReply = true;
            if (_threadHalted)
            {
                _runMode = step ? ResumeMode.Step : ResumeMode.Continue;
                _stepNeedsInstruction = false;
                _threadHalted = false;
                Monitor.PulseAll(_gate);
            }
            else
            {
                _runMode = step ? ResumeMode.Step : ResumeMode.Continue;
                _stepNeedsInstruction = step;
            }
        }
    }

    private void SendPacket(NetworkStream stream, string payload)
    {
        string encoded = GdbProtocol.EncodePacket(payload);
        _lastSentPacket = encoded;
        WriteRaw(stream, encoded);
    }

    private static void WriteRaw(NetworkStream stream, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    private enum ResumeMode
    {
        Continue,
        Step,
        Stopped,
    }


}
