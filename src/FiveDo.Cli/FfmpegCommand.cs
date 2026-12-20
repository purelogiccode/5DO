using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using FiveDo.Core;
using FiveDo.Host;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class FfmpegCommand
{
    public static int Run(string[] args)
    {
        var json = HasFlag(args, "--json");
        var force = HasFlag(args, "--force");
        string action = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "status";
        FfmpegDownloadSource? source = FfmpegProvisioner.CurrentSource;
        if (string.Equals(action, "status", StringComparison.Ordinal))
        {
            string? path = FfmpegProvisioner.FindInstalled();
            bool ok = path is not null && FfmpegProvisioner.VerifyExecutable(path, expectedVersion: null);
            var result = new CliFfmpegResult(
                ok,
                path,
                path is null ? null : FfmpegProvisioner.GetVersion(path),
                source?.Platform,
                source?.Url,
                source?.Sha256,
                path is null ? null : new FileInfo(path).Length,
                ok ? null : "FFmpeg is not installed or is not usable.");
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliFfmpegResult));
            }
            else if (ok)
            {
                Console.WriteLine($"FFmpeg is ready: {path}");
            }
            else
            {
                Console.Error.WriteLine("FFmpeg is not installed. Run '5do ffmpeg install'.");
            }

            return ok ? 0 : 1;
        }

        if (!string.Equals(action, "install", StringComparison.Ordinal))
        {
            throw new ArgumentException("ffmpeg expects 'status' or 'install'.", nameof(args));
        }

        try
        {
            IProgress<FfmpegInstallProgress>? progress = json
                ? null
                : new Progress<FfmpegInstallProgress>(value =>
                {
                    if (value.TotalBytes > 0)
                    {
                        Console.Error.Write(
                            $"\r{value.Stage}: {value.Percent:F0}% ({value.BytesReceived / (1024.0 * 1024.0):F1} MiB)");
                    }
                    else
                    {
                        Console.Error.Write($"\r{value.Stage}");
                    }
                });
            FfmpegInstallResult installed = FfmpegProvisioner
                .InstallAsync(progress, force, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFfmpegResult(
                        true,
                        installed.Path,
                        installed.Version,
                        source?.Platform,
                        installed.SourceUrl,
                        installed.Sha256,
                        installed.Bytes,
                        null),
                    CliJsonContext.Default.CliFfmpegResult));
            }
            else
            {
                Console.Error.WriteLine();
                Console.WriteLine($"FFmpeg {installed.Version} installed: {installed.Path}");
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFfmpegResult(
                        false,
                        null,
                        null,
                        source?.Platform,
                        source?.Url,
                        source?.Sha256,
                        null,
                        exception.Message),
                    CliJsonContext.Default.CliFfmpegResult));
            }
            else
            {
                Console.Error.WriteLine($"error: FFmpeg installation failed: {exception.Message}");
            }

            return 1;
        }
    }
}
