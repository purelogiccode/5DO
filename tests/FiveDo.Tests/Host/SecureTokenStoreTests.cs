using System;
using System.IO;
using System.Text;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

/// <summary>Covers secure RetroAchievements token storage and plaintext migration.</summary>
public sealed class SecureTokenStoreTests
{
    [Fact]
    public void WindowsDpapi_RoundTripsAndDoesNotStorePlaintext()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));

        Assert.True(store.IsAvailable);
        Assert.Equal("Windows DPAPI", store.BackendName);
        Assert.True(store.Save("secret-token-123"));
        Assert.True(File.Exists(store.FilePath));
        Assert.DoesNotContain(
            "secret-token-123",
            Encoding.UTF8.GetString(File.ReadAllBytes(store.FilePath)),
            StringComparison.Ordinal);
        Assert.Equal("secret-token-123", store.Load());
        Assert.True(store.Clear());
        Assert.False(File.Exists(store.FilePath));
        Assert.Null(store.Load());
    }

    [Fact]
    public void Run_DrainsLargeStdoutAndStderrWithoutDeadlock()
    {
        SecureTokenStore.CommandResult result;
        if (OperatingSystem.IsWindows())
        {
            result = SecureTokenStore.Run(
                "cmd.exe",
                [
                    "/c",
                    "(for /l %i in (1,1,1000) do @echo out-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx) "
                    + "& (for /l %i in (1,1,1000) do @echo err-yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy 1>&2)",
                ],
                stdin: null);
        }
        else
        {
            result = SecureTokenStore.Run(
                "/bin/sh",
                [
                    "-c",
                    "i=0; while [ $i -lt 1000 ]; do echo out-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx; "
                    + "echo err-yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy >&2; i=$((i+1)); done",
                ],
                stdin: null);
        }

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("out-", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadWithoutASettingsFileRestoresTheSecureToken()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        Assert.True(store.Save("existing-token"));

        AppSettings loaded = AppSettingsStore.Load(
            Path.Combine(temp.Path, "missing-settings.json"),
            store);

        Assert.Equal("existing-token", loaded.RetroAchievementsToken);
    }

    [Fact]
    public void Save_DoesNotSerializeTheTokenAndSyncsTheSecureStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        var settings = new AppSettings { RetroAchievementsToken = "secret-token-456" };

        Assert.True(AppSettingsStore.Save(settings, settingsPath, store));

        var json = File.ReadAllText(settingsPath);
        Assert.DoesNotContain("secret-token-456", json, StringComparison.Ordinal);
        Assert.DoesNotContain("RetroAchievementsToken", json, StringComparison.Ordinal);
        Assert.Equal("secret-token-456", store.Load());
    }

    [Fact]
    public void Load_MigratesLegacyPlaintextTokenAndRemovesIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        File.WriteAllText(
            settingsPath,
            $"{{\"SettingsVersion\": {AppSettings.CurrentVersion}, "
            + "\"RetroAchievementsToken\": \"legacy-token-789\"}");

        AppSettings loaded = AppSettingsStore.Load(settingsPath, store);

        Assert.Equal("legacy-token-789", loaded.RetroAchievementsToken);
        Assert.Equal("legacy-token-789", store.Load());
        var json = File.ReadAllText(settingsPath);
        Assert.DoesNotContain("legacy-token-789", json, StringComparison.Ordinal);
        Assert.DoesNotContain("RetroAchievementsToken", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_InvalidJsonPreservesTheSecureTokenAndSaveDoesNotClearIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        Assert.True(store.Save("existing-token"));
        File.WriteAllText(settingsPath, "{invalid json");

        AppSettings loaded = AppSettingsStore.Load(settingsPath, store);

        Assert.Equal("existing-token", loaded.RetroAchievementsToken);
        Assert.True(AppSettingsStore.Save(loaded, settingsPath, store));
        Assert.Equal("existing-token", store.Load());
    }

    [Fact]
    public void Load_CorruptDpapiFile_ReportsFailureAndLeavesFileIntact()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        byte[] corrupt = [1, 2, 3, 4];
        File.WriteAllBytes(store.FilePath, corrupt);

        Assert.Null(store.Load());
        Assert.True(store.LastLoadFailed);
        AppSettings loaded = AppSettingsStore.Load(settingsPath, store);
        Assert.Equal(string.Empty, loaded.RetroAchievementsToken);
        Assert.True(AppSettingsStore.Save(loaded, settingsPath, store));
        Assert.Equal(corrupt, File.ReadAllBytes(store.FilePath));
    }

    [Fact]
    public void Load_MissingDpapiFile_IsNotAFailure()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));

        Assert.Null(store.Load());
        Assert.False(store.LastLoadFailed);
    }

    [Fact]
    public void Save_WithAnEmptyTokenClearsTheSecureStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var store = new SecureTokenStore(Path.Combine(temp.Path, "ra-token.dat"));
        var settings = new AppSettings { RetroAchievementsToken = "token-to-clear" };
        Assert.True(AppSettingsStore.Save(settings, settingsPath, store));
        Assert.Equal("token-to-clear", store.Load());

        Assert.True(store.Save(string.Empty));
        Assert.Null(store.Load());
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fivedo-secure-token-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
