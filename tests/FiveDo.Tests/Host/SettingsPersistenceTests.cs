using System;
using System.IO;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class SettingsPersistenceTests
{
    [Fact]
    public void Save_WhenPerGameConfigWriteFails_RollsBackEarlierConfigsAndSettings()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        string configDirectory = Path.Combine(temp.Path, "game-configs");
        Directory.CreateDirectory(configDirectory);
        Directory.CreateDirectory(Path.Combine(configDirectory, "ZZZ222.json"));
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "AAA111", "renderer", "Vulkan");
        GameSettingsOverrides.Set(settings, "ZZZ222", "renderer", "Vulkan");

        SettingsSaveResult result = SettingsPersistence.SaveWithResult(
            settings,
            settingsPath,
            new SecureTokenStore(Path.Combine(temp.Path, "token.dat")),
            new SecureTokenStore(Path.Combine(temp.Path, "web-api-key.dat")));

        Assert.False(result.Succeeded);
        Assert.True(result.SettingsSaved);
        Assert.False(result.GameConfigsSaved);
        Assert.NotNull(result.Error);
        Assert.False(File.Exists(Path.Combine(configDirectory, "AAA111.json")));
        Assert.True(File.Exists(settingsPath));
    }

    [Fact]
    public void Save_WhenSettingsWriteFails_RollsBackPerGameConfigs()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        Directory.CreateDirectory(settingsPath);
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");

        bool saved = SettingsPersistence.Save(settings, settingsPath);

        Assert.False(saved);
        Assert.False(File.Exists(Path.Combine(temp.Path, "game-configs", "ABC123.json")));
    }

    [Fact]
    public void Save_Success_WritesSettingsAndPerGameConfig()
    {
        using var temp = new TemporaryDirectory();
        string settingsPath = Path.Combine(temp.Path, "settings.json");
        var settings = new AppSettings();
        GameSettingsOverrides.Set(settings, "ABC123", "renderer", "Vulkan");

        bool saved = SettingsPersistence.Save(settings, settingsPath);

        Assert.True(saved);
        Assert.True(File.Exists(settingsPath));
        Assert.True(File.Exists(Path.Combine(temp.Path, "game-configs", "ABC123.json")));
    }
    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-arch-" + Guid.NewGuid().ToString("N"));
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
