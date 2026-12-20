using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;
using FiveDo.Platform;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class UpdateCommand
{
    public static int Run(string[] args)
    {
        return RunCore(args);
    }

    private static int RunCore(string[] args)
    {
        var json = HasFlag(args, "--json");
        var force = HasFlag(args, "--force");
        var yes = HasFlag(args, "--yes");
        var action = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "check";
        if (action is not ("check" or "download" or "install"))
        {
            throw new ArgumentException(
                "The update action must be check, download, or install.",
                nameof(args));
        }

        if (string.Equals(action, "install", StringComparison.Ordinal) && yes)
        {
            if (InstanceLock.IsBypassed)
            {
                return WritePackageFailure(
                    json,
                    "Automatic updates cannot run with FIVEDO_ALLOW_MULTIPLE=1. "
                    + "Unset it, close 5DO, and retry.");
            }

            if (!InstanceLock.TryAcquire(
                    PortablePaths.DataDirectory,
                    out InstanceLock? updateLock,
                    out var conflict))
            {
                return WritePackageFailure(
                    json,
                    "Close the running 5DO desktop before applying an update. "
                    + (conflict ?? "Another 5DO instance is using this data directory."));
            }

            using (updateLock)
            {
                return RunUpdateCore(json, force, yes, action);
            }
        }

        return RunUpdateCore(json, force, yes, action);
    }

    private static int RunUpdateCore(bool json, bool force, bool yes, string action)
    {
        UpdateCheckResult result = UpdateChecker.CheckAsync(force).GetAwaiter().GetResult();
        if (result.Info is not { } info)
        {
            return string.Equals(action, "check", StringComparison.Ordinal)
                ? WriteCheckFailure(json, result.Error ?? "The update check failed.", result.FromCache)
                : WritePackageFailure(json, result.Error ?? "The update check failed.");
        }

        if (string.Equals(action, "check", StringComparison.Ordinal))
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliUpdateResult(
                        true,
                        null,
                        info.CurrentVersion,
                        info.LatestVersion,
                        info.UpdateAvailable,
                        info.ReleaseName,
                        info.ReleasePageUrl,
                        info.DownloadUrl,
                        info.PublishedAtUtc,
                        result.FromCache,
                        info.AssetName,
                        info.ChecksumsUrl,
                        info.CanAutoUpdate),
                    CliJsonContext.Default.CliUpdateResult));
                return 0;
            }

            Console.WriteLine(info.Summary);
            Console.WriteLine($"Latest release: {info.ReleaseName}");
            Console.WriteLine($"Release page:   {info.ReleasePageUrl}");
            if (info.UpdateAvailable)
            {
                Console.WriteLine($"Download:       {info.DownloadUrl}");
                Console.WriteLine("Use 'update --force' to bypass the local cache.");
                if (info.CanAutoUpdate)
                {
                    Console.WriteLine("Run 'update download' to fetch and verify the bundle, then 'update install --yes'.");
                }
            }

            return 0;
        }

        if (!info.UpdateAvailable)
        {
            return WritePackageFailure(json, info.Summary);
        }

        if (!info.CanAutoUpdate)
        {
            return WritePackageFailure(
                json,
                "This release does not publish a verifiable bundle for this platform. "
                + $"Download it from {info.ReleasePageUrl}.");
        }

        Console.Error.WriteLine($"Downloading {info.AssetName}...");
        UpdatePackage package = UpdateDownloader
            .DownloadAsync(info, progress: null, cancellationToken: CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        Console.Error.WriteLine("SHA-256 verified.");

        if (string.Equals(action, "download", StringComparison.Ordinal))
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliUpdatePackageResult(
                        true,
                        null,
                        package.Version,
                        package.AssetName,
                        package.PackagePath,
                        package.Sha256,
                        null,
                        null,
                        false,
                        package.ReleasePageUrl),
                    CliJsonContext.Default.CliUpdatePackageResult));
            }
            else
            {
                Console.WriteLine($"Downloaded 5DO {package.Version} to {package.PackagePath}");
                Console.WriteLine($"SHA-256: {package.Sha256}");
                Console.WriteLine("Run 'update install --yes' to stage and restart automatically.");
            }

            return 0;
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(package);
        if (!plan.CanInstall)
        {
            return WritePackageFailure(json, $"{plan.Message} Download it from {info.ReleasePageUrl}.");
        }

        var scheduled = false;
        if (yes)
        {
            scheduled = UpdateInstaller.Launch(plan);
            if (!scheduled)
            {
                return WritePackageFailure(json, "The update helper could not be started.");
            }
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdatePackageResult(
                    true,
                    null,
                    package.Version,
                    package.AssetName,
                    package.PackagePath,
                    package.Sha256,
                    plan.Kind.ToString(),
                    plan.TargetPath,
                    scheduled,
                    package.ReleasePageUrl),
                CliJsonContext.Default.CliUpdatePackageResult));
        }
        else
        {
            Console.WriteLine($"Staged 5DO {package.Version} for {plan.TargetPath} ({plan.Kind}).");
            Console.WriteLine(plan.Message);
            if (scheduled)
            {
                Console.WriteLine("The update helper is running. 5DO will close and restart.");
            }
            else
            {
                Console.WriteLine("Run 'update install --yes' to close 5DO and apply it.");
            }
        }

        return 0;
    }

    private static int WriteCheckFailure(bool json, string message, bool fromCache)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdateResult(
                    false,
                    message,
                    FiveDoVersion.Version,
                    null,
                    false,
                    null,
                    null,
                    null,
                    null,
                    fromCache),
                CliJsonContext.Default.CliUpdateResult));
        }
        else
        {
            Console.Error.WriteLine($"error: {message}");
        }

        return 1;
    }

    private static int WritePackageFailure(bool json, string message)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdatePackageResult(
                    false,
                    message,
                    FiveDoVersion.Version,
                    string.Empty,
                    null,
                    null,
                    null,
                    null,
                    false,
                    null),
                CliJsonContext.Default.CliUpdatePackageResult));
        }
        else
        {
            Console.Error.WriteLine($"error: {message}");
        }

        return 1;
    }
}
