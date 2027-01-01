using System;
using System.IO;

namespace FiveDo.Tests.Core;

[Collection("Console")]
public sealed class PortablePathsTests
{
    [Fact]
    public void ResolveDataDirectory_UsesTheApplicationDirectoryWhenPortable()
    {
        var applicationDirectory = Path.Combine(Path.GetTempPath(), "fivedo-app");

        var resolved = PortablePaths.ResolveDataDirectory(applicationDirectory, portable: true, overrideDirectory: null);

        Assert.Equal(Path.GetFullPath(applicationDirectory), resolved);
    }

    [Fact]
    public void ResolveDataDirectory_UsesPerUserDataWhenNotPortable()
    {
        var applicationDirectory = Path.Combine(Path.GetTempPath(), "fivedo-app");

        var resolved = PortablePaths.ResolveDataDirectory(applicationDirectory, portable: false, overrideDirectory: null);

        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "5DO"),
            resolved);
    }

    [Fact]
    public void ResolveDataDirectory_PlacesNamedProfilesUnderProfiles()
    {
        var applicationDirectory = Path.Combine(Path.GetTempPath(), "fivedo-app");

        var resolved = PortablePaths.ResolveDataDirectory(
            applicationDirectory,
            portable: true,
            overrideDirectory: null,
            profileName: "work profile");

        Assert.Equal(
            Path.Combine(Path.GetFullPath(applicationDirectory), "profiles", "work_profile"),
            resolved);
    }

    [Fact]
    public void NormalizeProfileName_RejectsTraversalAndEmptyNames()
    {
        Assert.Equal(".._.._escape", PortablePaths.NormalizeProfileName("../../escape"));
        Assert.Equal("desk-top.1", PortablePaths.NormalizeProfileName("desk-top.1"));
        Assert.Equal("...", PortablePaths.NormalizeProfileName("..."));
        Assert.Throws<ArgumentException>(() => PortablePaths.NormalizeProfileName(" "));
    }

    [Fact]
    public void DefaultProfile_IsStoredAndClearedInTheBaseDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-profile-{Guid.NewGuid():N}");
        try
        {
            Assert.Equal("work_profile", PortablePaths.SetDefaultProfile("work profile", directory));
            Assert.Equal("work_profile", PortablePaths.GetDefaultProfile(directory));
            Assert.True(File.Exists(Path.Combine(directory, PortablePaths.DefaultProfileFileName)));

            Assert.Null(PortablePaths.SetDefaultProfile(null, directory));
            Assert.Null(PortablePaths.GetDefaultProfile(directory));
            Assert.False(File.Exists(Path.Combine(directory, PortablePaths.DefaultProfileFileName)));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void ProfileName_FreezesTheActiveDefaultAndFallsBackFromInvalidEnvironmentNames()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"fivedo-profile-{Guid.NewGuid():N}");
        string? previousData = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR");
        string? previousProfile = Environment.GetEnvironmentVariable("FIVEDO_PROFILE");
        try
        {
            Directory.CreateDirectory(directory);
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", directory);
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", null);
            PortablePaths.ResetActiveProfileCacheForTests();
            Assert.Null(PortablePaths.ProfileName);
            Assert.Equal(Path.GetFullPath(directory), PortablePaths.DataDirectory);

            Assert.Equal("next", PortablePaths.SetDefaultProfile("next", directory));
            Assert.Null(PortablePaths.ProfileName);
            Assert.Equal(Path.GetFullPath(directory), PortablePaths.DataDirectory);

            PortablePaths.ResetActiveProfileCacheForTests();
            Assert.Equal("next", PortablePaths.ProfileName);
            Assert.Equal(
                Path.Combine(Path.GetFullPath(directory), "profiles", "next"),
                PortablePaths.DataDirectory);

            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", "..");
            Assert.Equal("next", PortablePaths.ProfileName);
            Assert.False(PortablePaths.TryNormalizeProfileName("..", out _));
            Assert.True(PortablePaths.TryNormalizeProfileName("desk-top.1", out string normalized));
            Assert.Equal("desk-top.1", normalized);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", previousData);
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", previousProfile);
            PortablePaths.ResetActiveProfileCacheForTests();
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void GetDefaultProfile_RejectsAnInvalidStoredName()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"fivedo-profile-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, PortablePaths.DefaultProfileFileName), "..");
            Assert.Null(PortablePaths.GetDefaultProfile(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ResolveDataDirectory_PrefersAnExplicitOverride()
    {
        var applicationDirectory = Path.Combine(Path.GetTempPath(), "fivedo-app");
        var overrideDirectory = Path.Combine(Path.GetTempPath(), "fivedo-instance");

        var resolved = PortablePaths.ResolveDataDirectory(applicationDirectory, portable: true, overrideDirectory);

        Assert.Equal(Path.GetFullPath(overrideDirectory), resolved);
    }
}
