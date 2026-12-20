using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Cpu;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Host.Debugging;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Madam;
using FiveDo.Platform;
using FiveDo.Storage;
using FiveDo.Video;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class DisassembleCommand
{
    public static int Run(string[] args)
    {
        ParsedOptions options = Parse(args);
        var path = options.Positional ?? throw new ArgumentException("disasm needs a binary path.", nameof(args));
        var offset = options.GetInt("--offset", 0);
        var count = options.GetInt("--count", 32);
        var baseAddress = options.GetUInt32("--base", 0) ?? 0;
        var bytes = File.ReadAllBytes(path);
        if (offset < 0 || offset >= bytes.Length)
        {
            throw new ArgumentException($"The offset 0x{offset:x} is outside the file.", nameof(args));
        }

        var words = Math.Min(count, (bytes.Length - offset) / 4);
        for (var i = 0; i < words; i++)
        {
            var address = baseAddress + (uint)(offset + (i * 4));
            var word = BitConverter.ToUInt32(bytes, offset + (i * 4));
            Console.WriteLine($"{address:x8} {word:x8} {ArmDisassembler.Disassemble(word, address)}");
        }

        return 0;
    }
}
