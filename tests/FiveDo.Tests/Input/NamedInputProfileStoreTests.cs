using System;
using System.IO;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class NamedInputProfileStoreTests
{
    [Fact]
    public void SaveLoadListAndDelete_RoundtripNamedProfiles()
    {
        using var temp = new TemporaryDirectory();
        var profile = InputProfile.CreateDefault();
        profile.Hotkeys["Screenshot"] = "F14";
        profile.GamepadStickCurve = 1.4f;

        Assert.Equal("Arcade", NamedInputProfileStore.Save("Arcade", profile, temp.Path));
        Assert.Equal("Desktop", NamedInputProfileStore.Save("Desktop", profile, temp.Path));

        Assert.Equal(
            ["Arcade", "Desktop"],
            NamedInputProfileStore.List(temp.Path));

        InputProfile loaded = NamedInputProfileStore.Load("arcade", temp.Path);
        Assert.Equal("F14", loaded.Hotkeys["Screenshot"]);
        Assert.Equal(1.4f, loaded.GamepadStickCurve);
        Assert.Equal("Arcade", NamedInputProfileStore.Save("arcade", profile, temp.Path));
        Assert.Equal(["Arcade", "Desktop"], NamedInputProfileStore.List(temp.Path));
        Assert.True(NamedInputProfileStore.Delete("Arcade", temp.Path));
        Assert.False(NamedInputProfileStore.Delete("Arcade", temp.Path));
        Assert.Equal(["Desktop"], NamedInputProfileStore.List(temp.Path));
    }

    [Fact]
    public void ImportAndExport_CopyTheJsonFormat()
    {
        using var temp = new TemporaryDirectory();
        var source = Path.Combine(temp.Path, "Imported Pad.json");
        var profile = InputProfile.CreateDefault();
        profile.GamepadDeadZone = 0.25f;
        InputProfileStore.Save(source, profile);

        var name = NamedInputProfileStore.Import(source, directory: temp.Path);
        Assert.Equal("Imported_Pad", name);
        Assert.Equal(
            Path.Combine(temp.Path, "Imported_Pad.json"),
            NamedInputProfileStore.GetPath(name, temp.Path));

        var destination = Path.Combine(temp.Path, "exported", "copy.json");
        Assert.Equal(
            Path.GetFullPath(destination),
            NamedInputProfileStore.Export(name, destination, temp.Path));
        InputProfile exported = InputProfileStore.Load(destination);
        Assert.Equal(0.25f, exported.GamepadDeadZone);
    }

    [Fact]
    public void ListAndLoad_HandleMissingFiles()
    {
        using var temp = new TemporaryDirectory();
        var directory = Path.Combine(temp.Path, "absent");

        Assert.Empty(NamedInputProfileStore.List(directory));
        Assert.Throws<FileNotFoundException>(
            () => NamedInputProfileStore.Load("Missing", directory));
        Assert.Throws<FileNotFoundException>(
            () => NamedInputProfileStore.Import(Path.Combine(directory, "Missing.json"), directory: directory));
    }

    [Fact]
    public void GetPath_NormalizesSeparatorsAndRejectsEmptyNames()
    {
        using var temp = new TemporaryDirectory();

        Assert.Equal(
            Path.Combine(temp.Path, "My_Pad.json"),
            NamedInputProfileStore.GetPath("My/Pad", temp.Path));
        Assert.Equal(
            Path.Combine(temp.Path, "sub_dir.json"),
            NamedInputProfileStore.GetPath("sub\\dir", temp.Path));
        Assert.Throws<ArgumentException>(() => NamedInputProfileStore.GetPath("..", temp.Path));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fivedo-input-profiles-{Guid.NewGuid():N}");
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
