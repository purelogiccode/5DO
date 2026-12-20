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
using static FiveDo.Cli.PatchCommand;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class DiscPatchCommand
{
    public static int Run(string[] args)
    {
        if (args.Length >= 3
            && string.Equals(args[2], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            return Inspect(args);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var sourcePath = options.Positional
            ?? throw new ArgumentException("disc patch needs a source ISO/BIN/IMG/CHD path.", nameof(args));
        var patchPath = options.Get("--patch")
            ?? throw new ArgumentException("disc patch needs --patch <ips|bps|xdelta3>.", nameof(args));
        var outputPath = options.Get("--out")
            ?? throw new ArgumentException("disc patch needs --out <patched-image>.", nameof(args));

        DiscPatchResult result = DiscPatch.Apply(
            sourcePath,
            patchPath,
            outputPath,
            options.Get("--source-sha256"),
            options.Get("--target-sha256"),
            options.Get("--chd-parent"));
        var patchResult = new CliDiscPatchResult(
            Ok: true,
            Source: Path.GetFullPath(sourcePath),
            Patch: Path.GetFullPath(patchPath),
            Output: Path.GetFullPath(outputPath),
            Format: result.Format.ToString().ToLowerInvariant(),
            SourceBytes: result.SourceBytes,
            TargetBytes: result.TargetBytes,
            SourceSha256: result.SourceSha256,
            TargetSha256: result.TargetSha256,
            SourceCrc32: result.SourceCrc32,
            TargetCrc32: result.TargetCrc32,
            PatchCrc32: result.PatchCrc32,
            SecondaryCompressor: result.SecondaryCompressor,
            WindowCount: result.WindowCount,
            ApplicationHeader: result.ApplicationHeader,
            DeclaredSourceSha256: result.DeclaredSourceSha256,
            DeclaredTargetSha256: result.DeclaredTargetSha256,
            OutputBytes: result.OutputBytes,
            OutputSha256: result.OutputSha256);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                patchResult,
                CliJsonContext.Default.CliDiscPatchResult));
        }
        else
        {
            Console.WriteLine($"format:  {patchResult.Format}");
            Console.WriteLine($"source:  {patchResult.Source}");
            Console.WriteLine($"patch:   {patchResult.Patch}");
            Console.WriteLine($"output:  {patchResult.Output}");
            Console.WriteLine($"bytes:   {patchResult.SourceBytes} -> {patchResult.TargetBytes}");
            Console.WriteLine($"sha256:  {patchResult.SourceSha256} -> {patchResult.TargetSha256}");
            if (patchResult.OutputSha256 is { } outputSha
                && !string.Equals(outputSha, patchResult.TargetSha256, StringComparison.Ordinal))
            {
                Console.WriteLine($"output:  {patchResult.OutputBytes} bytes, sha256 {outputSha}");
            }

            if (patchResult.SourceCrc32 is { } sourceCrc && patchResult.TargetCrc32 is { } targetCrc)
            {
                Console.WriteLine($"crc32:   0x{sourceCrc:x8} -> 0x{targetCrc:x8}");
            }

            if (patchResult.PatchCrc32 is { } patchCrc)
            {
                Console.WriteLine($"patch crc32: 0x{patchCrc:x8}");
            }

            if (patchResult.SecondaryCompressor is { } secondary)
            {
                Console.WriteLine($"secondary: {secondary}");
            }

            if (patchResult.WindowCount > 0)
            {
                Console.WriteLine($"windows: {patchResult.WindowCount}");
            }

            if (!string.IsNullOrEmpty(patchResult.ApplicationHeader))
            {
                Console.WriteLine($"app header: {patchResult.ApplicationHeader}");
            }

            if (!string.IsNullOrEmpty(patchResult.DeclaredSourceSha256))
            {
                Console.WriteLine($"declared source sha256: {patchResult.DeclaredSourceSha256}");
            }

            if (!string.IsNullOrEmpty(patchResult.DeclaredTargetSha256))
            {
                Console.WriteLine($"declared target sha256: {patchResult.DeclaredTargetSha256}");
            }
        }

        return 0;
    }

    internal static int Inspect(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 3);
        var patchPath = options.Positional
            ?? throw new ArgumentException("disc patch inspect needs a patch path.", nameof(args));
        var sourcePath = options.Get("--source");
        DiscPatchInfo info = DiscPatch.Inspect(patchPath, sourcePath, options.Get("--chd-parent"));
        var result = new CliDiscPatchInfo(
            Ok: true,
            Patch: Path.GetFullPath(patchPath),
            Source: sourcePath is null ? null : Path.GetFullPath(sourcePath),
            Format: info.Format.ToString().ToLowerInvariant(),
            PatchBytes: info.PatchBytes,
            SourceBytes: info.SourceBytes,
            TargetBytes: info.TargetBytes,
            SourceCrc32: info.SourceCrc32,
            TargetCrc32: info.TargetCrc32,
            PatchCrc32: info.PatchCrc32,
            SecondaryCompressor: info.SecondaryCompressor,
            ApplicationHeader: info.ApplicationHeader,
            SourceName: info.SourceName,
            TargetName: info.TargetName,
            SourceSha256: info.SourceSha256,
            TargetSha256: info.TargetSha256,
            WindowCount: info.WindowCount,
            SourceSizeMatches: info.SourceSizeMatches,
            Note: info.Note);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliDiscPatchInfo));
            return 0;
        }

        Console.WriteLine($"format:    {result.Format}");
        Console.WriteLine($"patch:     {result.Patch}");
        Console.WriteLine($"bytes:     {result.PatchBytes}");
        if (result.Source is not null)
        {
            Console.WriteLine($"source:    {result.Source}");
        }

        if (result.SourceBytes is { } sourceBytes)
        {
            Console.WriteLine($"source bytes: {sourceBytes}");
        }

        if (result.TargetBytes is { } targetBytes)
        {
            Console.WriteLine($"target bytes: {targetBytes}");
        }

        if (result.WindowCount > 0)
        {
            Console.WriteLine($"windows:   {result.WindowCount}");
        }

        if (result.SecondaryCompressor is not null)
        {
            Console.WriteLine($"secondary: {result.SecondaryCompressor}");
        }

        if (result.SourceName is not null)
        {
            Console.WriteLine($"source name: {result.SourceName}");
        }

        if (result.TargetName is not null)
        {
            Console.WriteLine($"target name: {result.TargetName}");
        }

        if (result.SourceSha256 is not null)
        {
            Console.WriteLine($"source sha256: {result.SourceSha256}");
        }

        if (result.TargetSha256 is not null)
        {
            Console.WriteLine($"target sha256: {result.TargetSha256}");
        }

        if (result.SourceCrc32 is { } sourceCrc)
        {
            Console.WriteLine($"source crc32: 0x{sourceCrc:x8}");
        }

        if (result.TargetCrc32 is { } targetCrc)
        {
            Console.WriteLine($"target crc32: 0x{targetCrc:x8}");
        }

        if (result.PatchCrc32 is { } patchCrc)
        {
            Console.WriteLine($"patch crc32: 0x{patchCrc:x8}");
        }

        if (result.SourceSizeMatches is { } matches)
        {
            Console.WriteLine($"source matches: {(matches ? "yes" : "no")}");
        }

        if (!string.IsNullOrEmpty(result.ApplicationHeader))
        {
            Console.WriteLine($"app header: {result.ApplicationHeader}");
        }

        if (!string.IsNullOrEmpty(result.Note))
        {
            Console.WriteLine($"note:      {result.Note}");
        }

        return 0;
    }
}
