using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FiveDo.Diagnostics;

namespace FiveDo.Tests.Diagnostics;

public sealed class DiagnosticsBundleTests
{
    [Fact]
    public void Create_WritesScrubbedSettingsLogsAndManifest()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var settingsPath = Path.Combine(root, "settings.json");
            var jsonRoot = root.Replace("\\", "\\\\", StringComparison.Ordinal);
            File.WriteAllText(
                settingsPath,
                $$"""
                {
                  "DiscPath": "{{jsonRoot}}\\game.chd",
                  "RecentDiscs": ["{{jsonRoot}}\\game.chd"],
                  "BiosFolder": "{{jsonRoot}}\\bios",
                  "AudioDevice": "Speakers",
                  "RetroAchievementsUsername": "player",
                  "RetroAchievementsToken": "super-secret-token",
                  "RetroAchievementsHost": "https://example.invalid",
                  "RetroAchievementsWebApiKey": "web-secret-key",
                  "PatchesDirectory": "relative\\\\patches",
                  "DiscDatPath": "relative\\\\discs.dat",
                  "OdeRoot": "relative\\\\ode",
                  "donationEmail": "donor@example.com",
                  "Volume": 0.75,
                  "Notes": "user {{Environment.UserName}}"
                }
                """);
            var logs = Path.Combine(root, "logs");
            Directory.CreateDirectory(logs);
            File.WriteAllText(
                Path.Combine(logs, "5do-01.log"),
                $"INFO starting {root} for {Environment.UserName}{Environment.NewLine}");
            var frame = Path.Combine(root, "frame.png");
            File.WriteAllBytes(frame, [1, 2, 3, 4]);
            var hardware = Path.Combine(root, "hardware.json");
            File.WriteAllText(
                hardware,
                $$"""
                {
                  "frame": 12,
                  "note": "{{jsonRoot}}\\hardware.json"
                }
                """);

            var output = Path.Combine(root, "bundle.zip");
            DiagnosticsBundleResult result = DiagnosticsBundle.Create(
                output,
                new DiagnosticsBundleOptions
                {
                    SettingsPath = settingsPath,
                    LogDirectory = logs,
                    FramePath = frame,
                    HardwareSnapshotPath = hardware,
                    Notes = "crash in " + root,
                });

            Assert.True(File.Exists(result.Path));
            Assert.Contains("manifest.json", result.Entries, StringComparer.Ordinal);
            Assert.Contains("environment.txt", result.Entries, StringComparer.Ordinal);
            Assert.Contains("settings.json", result.Entries, StringComparer.Ordinal);
            Assert.Contains("logs/5do-01.log", result.Entries, StringComparer.Ordinal);
            Assert.Contains("frame.png", result.Entries, StringComparer.Ordinal);
            Assert.Contains("hardware.json", result.Entries, StringComparer.Ordinal);
            Assert.True(result.ScrubHits > 0);

            using ZipArchive archive = ZipFile.OpenRead(output);
            Assert.NotNull(archive.GetEntry("manifest.json"));
            Assert.NotNull(archive.GetEntry("environment.txt"));
            Assert.NotNull(archive.GetEntry("settings.json"));
            Assert.NotNull(archive.GetEntry("logs/5do-01.log"));
            Assert.NotNull(archive.GetEntry("frame.png"));
            Assert.NotNull(archive.GetEntry("hardware.json"));

            var settings = ReadText(archive, "settings.json");
            Assert.DoesNotContain("DiscPath", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("RecentDiscs", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("BiosFolder", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("AudioDevice", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("RetroAchievementsUsername", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("RetroAchievementsToken", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("super-secret-token", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("RetroAchievementsHost", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("RetroAchievementsWebApiKey", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("web-secret-key", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("PatchesDirectory", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("DiscDatPath", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("OdeRoot", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("relative", settings, StringComparison.Ordinal);
            Assert.DoesNotContain("donationEmail", settings, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("donor@example.com", settings, StringComparison.Ordinal);
            Assert.DoesNotContain(root, settings, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("0.75", settings, StringComparison.Ordinal);

            var log = ReadText(archive, "logs/5do-01.log");
            Assert.DoesNotContain(root, log, StringComparison.OrdinalIgnoreCase);
            // ScrubText deliberately ignores user names shorter than three characters
            // to avoid replacing common substrings; the Linux test VM uses "vm".
            if (Environment.UserName.Length >= 3)
            {
                Assert.DoesNotContain(Environment.UserName, log, StringComparison.Ordinal);
            }

            var environment = ReadText(archive, "environment.txt");
            if (Environment.UserName.Length >= 3)
            {
                Assert.DoesNotContain(Environment.UserName, environment, StringComparison.Ordinal);
            }

            Assert.Contains("Application Version:", environment, StringComparison.Ordinal);

            var manifest = ReadText(archive, "manifest.json");
            Assert.Contains("\"schemaVersion\": 1", manifest, StringComparison.Ordinal);
            Assert.Contains("\"settingsIncluded\": true", manifest, StringComparison.Ordinal);
            Assert.Contains("\"hardware.json\"", manifest, StringComparison.Ordinal);
            Assert.DoesNotContain(root, manifest, StringComparison.OrdinalIgnoreCase);
            var hardwareText = ReadText(archive, "hardware.json");
            Assert.Contains("\"frame\": 12", hardwareText, StringComparison.Ordinal);
            Assert.DoesNotContain(root, hardwareText, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Create_EvidenceDoesNotInflateScrubCount()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var frame = Path.Combine(root, "frame.png");
            File.WriteAllBytes(frame, [1, 2, 3, 4]);
            DiagnosticsBundleResult plain = DiagnosticsBundle.Create(Path.Combine(root, "plain.zip"));
            DiagnosticsBundleResult withEvidence = DiagnosticsBundle.Create(
                Path.Combine(root, "evidence.zip"),
                new DiagnosticsBundleOptions { FramePath = frame });

            Assert.Equal(plain.ScrubHits, withEvidence.ScrubHits);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Create_WorksWithoutOptionalEvidence()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var output = Path.Combine(root, "bundle.zip");
            DiagnosticsBundleResult result = DiagnosticsBundle.Create(output);

            Assert.Equal(
                ["environment.txt", "manifest.json"],
                result.Entries.OrderBy(name => name, StringComparer.Ordinal),
                StringComparer.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Create_IncludesM2ReportAndState()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var reportPath = Path.Combine(root, "m2.json");
            var jsonRoot = root.Replace("\\", "\\\\", StringComparison.Ordinal);
            File.WriteAllText(
                reportPath,
                $$"""
                {
                  "setName": "polystar",
                  "romZipPath": "{{jsonRoot}}\\polystar.zip"
                }
                """);
            var statePath = Path.Combine(root, "autosave.m2state");
            byte[] stateBytes = [9, 8, 7, 6];
            File.WriteAllBytes(statePath, stateBytes);
            var output = Path.Combine(root, "bundle.zip");

            DiagnosticsBundleResult result = DiagnosticsBundle.Create(
                output,
                new DiagnosticsBundleOptions
                {
                    M2ReportPath = reportPath,
                    M2StatePath = statePath,
                });

            Assert.Contains("m2.json", result.Entries, StringComparer.Ordinal);
            Assert.Contains("m2-state.bin", result.Entries, StringComparer.Ordinal);
            using ZipArchive archive = ZipFile.OpenRead(output);
            string report = ReadText(archive, "m2.json");
            Assert.Contains("\"setName\": \"polystar\"", report, StringComparison.Ordinal);
            Assert.DoesNotContain(root, report, StringComparison.OrdinalIgnoreCase);
            using Stream stateStream = archive.GetEntry("m2-state.bin")!.Open();
            using var memory = new MemoryStream();
            stateStream.CopyTo(memory);
            Assert.Equal(stateBytes, memory.ToArray());
            string manifest = ReadText(archive, "manifest.json");
            Assert.Contains("\"m2.json\"", manifest, StringComparison.Ordinal);
            Assert.Contains("\"m2-state.bin\"", manifest, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SanitizeSettings_DoesNotLeakNonObjectRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var settingsPath = Path.Combine(root, "settings.json");
            File.WriteAllText(settingsPath, $"[\"{root.Replace("\\", "\\\\", StringComparison.Ordinal)}\\\\private.iso\"]");
            int hits = 0;

            string sanitized = DiagnosticsBundle.SanitizeSettings(settingsPath, ref hits);

            Assert.DoesNotContain(root, sanitized, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("private.iso", sanitized, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("not a JSON object", sanitized, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SanitizeSettings_ScrubsTheReadFailureMessage()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fivedo-bundle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var settingsPath = Path.Combine(root, "settings.json");
            Directory.CreateDirectory(settingsPath);
            int hits = 0;

            string sanitized = DiagnosticsBundle.SanitizeSettings(settingsPath, ref hits);

            Assert.DoesNotContain(root, sanitized, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("could not be read", sanitized, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string ReadText(ZipArchive archive, string name)
    {
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new InvalidDataException(name);
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
