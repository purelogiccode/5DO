using System;
using System.Text.Json;
using FiveDo.Audio;
using FiveDo.Core;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class AudioCommand
{
    public static int Run(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "devices", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions deviceOptions = Parse(args, startIndex: 2);
            var devicesResult = new CliAudioDevicesResult(
                Ok: true,
                Devices: OpenAlAudioOutput.EnumerateDevices(Logger.ForCategory(LogCategory.Audio)));
            if (deviceOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    devicesResult,
                    CliJsonContext.Default.CliAudioDevicesResult));
            }
            else
            {
                foreach (var device in devicesResult.Devices)
                {
                    Console.WriteLine(device);
                }
            }

            return 0;
        }

        if (args.Length < 2 || !string.Equals(args[1], "analyze", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("audio needs 'analyze <wav>' or 'devices'.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("audio analyze needs a WAV path.", nameof(args));
        AudioAnalysis analysis = AudioAnalyzer.Analyze(path);
        var result = new CliAudioResult(
            Ok: true,
            Path: analysis.File.Path,
            SampleRate: analysis.File.SampleRate,
            Channels: analysis.File.Channels,
            BitsPerSample: analysis.File.BitsPerSample,
            Frames: analysis.File.Frames,
            DurationSeconds: analysis.File.DurationSeconds,
            DataBytes: analysis.File.DataBytes,
            Peak: analysis.Statistics.Peak,
            Rms: analysis.Statistics.Rms,
            ClippedFrames: analysis.Statistics.ClippedFrames,
            SilentFrames: analysis.Statistics.SilentFrames,
            DcOffsetLeft: analysis.Statistics.DcOffsetLeft,
            DcOffsetRight: analysis.Statistics.DcOffsetRight);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliAudioResult));
        }
        else
        {
            Console.WriteLine($"path:        {result.Path}");
            Console.WriteLine($"format:      {result.SampleRate} Hz, {result.BitsPerSample}-bit, {result.Channels} channel(s)");
            Console.WriteLine($"frames:      {result.Frames}");
            Console.WriteLine($"duration:    {result.DurationSeconds:F3} s");
            Console.WriteLine($"peak:        {result.Peak}");
            Console.WriteLine($"rms:         {result.Rms:F1}");
            Console.WriteLine($"clipped:     {result.ClippedFrames}");
            Console.WriteLine($"silent:      {result.SilentFrames}");
            Console.WriteLine($"dc offset:   L {result.DcOffsetLeft:F2}, R {result.DcOffsetRight:F2}");
        }

        return 0;
    }
}
