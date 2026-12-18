using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Debugging;
using FiveDo.Machine;
using FiveDo.Tests.TestUtilities;

namespace FiveDo.Tests.Host;

public sealed class ArmGdbStubTests
{
    [Fact]
    public void GdbProtocol_EncodesEscapedPacketsAndChecksums()
    {
        string encoded = GdbProtocol.EncodePacket("A$B#C}D*E");

        Assert.StartsWith("$", encoded, StringComparison.Ordinal);
        int hash = encoded.IndexOf('#');
        Assert.True(hash > 0);
        string raw = encoded[1..hash];
        byte checksum = GdbProtocol.ComputeChecksum(Encoding.ASCII.GetBytes(raw));
        Assert.Equal(checksum.ToString("x2"), encoded[(hash + 1)..]);
        Assert.Contains("}\u0004", raw, StringComparison.Ordinal);
        Assert.Contains("}\u0003", raw, StringComparison.Ordinal);
        Assert.Contains("}]", raw, StringComparison.Ordinal);
        Assert.Contains("}\n", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void GdbStub_ConnectsAndReadsRegistersMemoryAndFeatures()
    {
        ExecuteWithStub(
            CpuBackendKind.Interpreter,
            (machine, _, client) =>
            {
                Assert.Equal("S05", client.SendCommand("?"));
                string supported = client.SendCommand("qSupported:multiprocess+;qRelocInsn+");
                Assert.Contains("PacketSize=4000", supported, StringComparison.Ordinal);
                Assert.Contains("qXfer:features:read+", supported, StringComparison.Ordinal);

                string xml = client.SendCommand("qXfer:features:read:target.xml:0,1000");
                Assert.StartsWith("l", xml, StringComparison.Ordinal);
                Assert.Contains("org.gnu.gdb.arm.core", xml, StringComparison.Ordinal);
                Assert.Contains("name=\"cpsr\"", xml, StringComparison.Ordinal);
                Assert.Contains("regnum=\"25\"", xml, StringComparison.Ordinal);

                string registers = client.SendCommand("g");
                Assert.Equal(17 * 8, registers.Length);
                Assert.Equal(0u, ParseBigEndian(registers, 0));
                Assert.Equal(EmulatorConstants.RomBase, ParseBigEndian(registers, 15 * 8));
                Assert.Equal(0x13u, ParseBigEndian(registers, 16 * 8));

                Assert.Equal("03000000", client.SendCommand("pf"));
                Assert.Equal("00000013", client.SendCommand("p19"));
                Assert.Equal("E01", client.SendCommand("p10"));

                Assert.Equal("OK", client.SendCommand("P0=12345678"));
                Assert.Equal("12345678", client.SendCommand("p0"));
                Assert.Equal("OK", client.SendCommand("P0=00000000"));

                Assert.Equal("e3a00001e2800002", client.SendCommand("m03000000,8"));
                Assert.Equal("OK", client.SendCommand("M00002000,4:deadbeef"));
                Assert.Equal("deadbeef", client.SendCommand("m00002000,4"));
                Assert.Equal(0xdeadbeefu, machine.Memory.Bus.Read32(0x2000));
                Assert.Equal("E01", client.SendCommand("M00002000,80000001:00"));
                Assert.Equal("deadbeef", client.SendCommand("m00002000,4"));

                Assert.Equal("OK", client.SendCommand("X00002004,4:WXYZ"));
                Assert.Equal("5758595a", client.SendCommand("m00002004,4"));

                Assert.Equal("OK", client.SendCommand("P0=11111111"));
                string invalidRegisters = string.Concat(
                    new string('0', 8),
                    "zzzzzzzz",
                    new string('0', (17 * 8) - 16));
                Assert.Equal("E01", client.SendCommand("G" + invalidRegisters));
                Assert.Equal("11111111", client.SendCommand("p0"));
            });
    }

    [Theory]
    [InlineData(CpuBackendKind.Interpreter, false)]
    [InlineData(CpuBackendKind.Jit, false)]
    [InlineData(CpuBackendKind.Interpreter, true)]
    [InlineData(CpuBackendKind.Jit, true)]
    public void GdbStub_BreakpointStepAndContinueStopAtTheSameInstructions(
        CpuBackendKind backend,
        bool useVCont)
    {
        ExecuteWithStub(
            backend,
            (machine, _, client) =>
            {
                Assert.Equal("S05", client.SendCommand("?"));
                Assert.Equal("OK", client.SendCommand("Z0,03000004,4"));

                if (useVCont)
                {
                    client.SendCommandWithoutReply("vCont;c");
                }
                else
                {
                    client.SendCommandWithoutReply("c");
                }

                Assert.Equal("S05", client.ReadPacket());
                Assert.Equal("03000004", client.SendCommand("pf"));
                Assert.Equal("00000001", client.SendCommand("p0"));

                Assert.Equal("OK", client.SendCommand("z0,03000004,4"));
                if (useVCont)
                {
                    client.SendCommandWithoutReply("vCont;s");
                }
                else
                {
                    client.SendCommandWithoutReply("s");
                }

                Assert.Equal("S05", client.ReadPacket());
                Assert.Equal("03000008", client.SendCommand("pf"));
                Assert.Equal("00000003", client.SendCommand("p0"));

                Assert.Equal("OK", client.SendCommand("Z0,03000010,4"));
                if (useVCont)
                {
                    client.SendCommandWithoutReply("vCont;c");
                }
                else
                {
                    client.SendCommandWithoutReply("c");
                }

                Assert.Equal("S05", client.ReadPacket());
                Assert.Equal("03000010", client.SendCommand("pf"));
                Assert.Equal("00002000", client.SendCommand("p1"));
                Assert.Equal("00000003", client.SendCommand("m00002000,4"));
                Assert.Equal(0x03000010u, machine.Cpu.ProgramCounter);
            });
    }

    [Fact]
    public void GdbStub_CtrlCInterruptsRunningTargetWithSignalsAndCanDetach()
    {
        ExecuteWithStub(
            CpuBackendKind.Interpreter,
            (machine, stub, client) =>
            {
                Assert.Equal("S05", client.SendCommand("?"));
                client.SendCommandWithoutReply("vCont;c");
                client.SendRawByte(0x03);
                Assert.Equal("S02", client.ReadPacket());

                string pcText = client.SendCommand("pf");
                uint pc = uint.Parse(pcText, System.Globalization.NumberStyles.HexNumber);
                Assert.InRange(pc, EmulatorConstants.RomBase, EmulatorConstants.RomBase + 0x10);

                Assert.Equal("OK", client.SendCommand("D"));
                Assert.True(
                    SpinWait.SpinUntil(() => !stub.IsClientConnected, TimeSpan.FromSeconds(5)));
                Assert.True(
                    SpinWait.SpinUntil(
                        () => machine.Cpu.ProgramCounter == EmulatorConstants.RomBase + 0x10,
                        TimeSpan.FromSeconds(5)));
            });
    }

    [Fact]
    public void CoreRunner_DebugStubStopsAtBreakpointAndStopUnblocksTheCoreThread()
    {
        FiveDoMachine machine = CreateHomebrewMachine(CpuBackendKind.Jit);
        using var stub = new ArmGdbStub(machine);
        stub.Start(0);
        using GdbTestClient client = GdbTestClient.Connect(stub.Port);
        Assert.True(stub.WaitForClient(TimeSpan.FromSeconds(5)));

        using var runner = new CoreRunner(machine);
        runner.RunAhead = 2;
        runner.DebugStub = stub;
        runner.Start();
        try
        {
            Assert.Equal("S05", client.SendCommand("?"));
            Assert.Equal("OK", client.SendCommand("Z0,03000004,4"));
            client.SendCommandWithoutReply("vCont;c");
            Assert.Equal("S05", client.ReadPacket());
            Assert.Equal("03000004", client.SendCommand("pf"));
            Assert.Equal("00000001", client.SendCommand("p0"));
        }
        finally
        {
            Assert.True(runner.StopAndWait());
        }

        Assert.False(runner.IsRunning);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToDisposedClosure",
        Justification = "The emulation task is stopped before the stub and cancellation source are disposed.")]
    private static void ExecuteWithStub(
        CpuBackendKind backend,
        Action<FiveDoMachine, ArmGdbStub, GdbTestClient> scenario)
    {
        FiveDoMachine machine = CreateHomebrewMachine(backend);
        using var stub = new ArmGdbStub(machine);
        stub.Start(0);
        using GdbTestClient client = GdbTestClient.Connect(stub.Port);
        Assert.True(stub.WaitForClient(TimeSpan.FromSeconds(5)), "The stub did not accept the client.");

        using var cancellation = new CancellationTokenSource();
        Task emulation = Task.Factory.StartNew(
            () =>
            {
                while (!cancellation.IsCancellationRequested)
                {
                    machine.RunFrame(false, stub.InstructionHook);
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        try
        {
            scenario(machine, stub, client);
        }
        finally
        {
            cancellation.Cancel();
            stub.Stop();
            try
            {
                emulation.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }
        }
    }

    private static FiveDoMachine CreateHomebrewMachine(CpuBackendKind backend)
    {
        uint romBase = EmulatorConstants.RomBase;
        uint[] program =
        [
            ArmTestAssembler.Mov(0, 1),
            ArmTestAssembler.AddImmediate(0, 0, 2),
            ArmTestAssembler.Mov(1, 0x2000),
            ArmTestAssembler.StrImmediate(0, 1),
            ArmTestAssembler.Branch(romBase + 0x10, romBase + 0x10),
        ];
        var rom = new byte[EmulatorConstants.RomBankSize];
        for (var index = 0; index < program.Length; index++)
        {
            uint word = program[index];
            int offset = index * 4;
            rom[offset] = (byte)(word >> 24);
            rom[offset + 1] = (byte)(word >> 16);
            rom[offset + 2] = (byte)(word >> 8);
            rom[offset + 3] = (byte)word;
        }

        var machine = new FiveDoMachine(new EmulatorTuning { CpuBackend = backend });
        machine.LoadBios(rom);
        machine.Reset();
        return machine;
    }

    private static uint ParseBigEndian(string text, int offset)
    {
        return uint.Parse(
            text.AsSpan(offset, 8),
            System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class GdbTestClient : IDisposable
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;

        private GdbTestClient(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
            _stream.ReadTimeout = 5000;
            _stream.WriteTimeout = 5000;
        }

        internal static GdbTestClient Connect(int port)
        {
            var client = new TcpClient();
            client.Connect(IPAddress.Loopback, port);
            client.NoDelay = true;
            return new GdbTestClient(client);
        }

        internal string SendCommand(string payload)
        {
            SendCommandWithoutReply(payload);
            return ReadPacket();
        }

        internal void SendCommandWithoutReply(string payload)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(FormatPacket(payload));
            _stream.Write(bytes, 0, bytes.Length);
            _stream.Flush();
            int ack = _stream.ReadByte();
            if (ack != '+')
            {
                throw new InvalidOperationException($"Expected '+' acknowledgment, got {ack}.");
            }
        }

        internal void SendRawByte(byte value)
        {
            _stream.WriteByte(value);
            _stream.Flush();
        }

        internal string ReadPacket()
        {
            while (true)
            {
                int next = _stream.ReadByte();
                if (next < 0)
                {
                    throw new EndOfStreamException("The GDB stub closed the connection.");
                }

                if (next == '$')
                {
                    break;
                }

                if (next is not ('+' or '-'))
                {
                    throw new InvalidDataException($"Unexpected byte 0x{next:x2} before packet.");
                }
            }

            var decoded = new StringBuilder();
            var rawChecksum = 0;
            var escape = false;
            while (true)
            {
                int next = _stream.ReadByte();
                if (next < 0)
                {
                    throw new EndOfStreamException("The GDB stub truncated a packet.");
                }

                byte value = (byte)next;
                if (!escape && value == (byte)'#')
                {
                    break;
                }

                rawChecksum = unchecked((byte)(rawChecksum + value));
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
            }

            int high = _stream.ReadByte();
            int low = _stream.ReadByte();
            if (high < 0 || low < 0)
            {
                throw new EndOfStreamException("The GDB stub truncated a checksum.");
            }

            int transmitted = int.Parse(
                $"{(char)high}{(char)low}",
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture);
            if (transmitted != rawChecksum)
            {
                throw new InvalidDataException(
                    $"Bad packet checksum: expected {rawChecksum:x2}, got {transmitted:x2}.");
            }

            return decoded.ToString();
        }

        public void Dispose()
        {
            _stream.Dispose();
            _client.Dispose();
        }

        private static string FormatPacket(string payload)
        {
            var builder = new StringBuilder(payload.Length + 4);
            builder.Append('$');
            byte checksum = 0;
            foreach (char character in payload)
            {
                byte value = (byte)character;
                if (value is (byte)'$' or (byte)'#' or (byte)'}' or (byte)'*')
                {
                    builder.Append('}');
                    checksum = unchecked((byte)(checksum + (byte)'}'));
                    value ^= 0x20;
                }

                checksum = unchecked((byte)(checksum + value));
                builder.Append((char)value);
            }

            builder.Append('#');
            builder.Append(checksum.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }
}
