using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FiveDo.Tests.DependencyRules;

/// <summary>
/// Guards the documented assembly dependency rules so a new project reference cannot
/// silently invert the layering.
/// </summary>
public sealed class DependencyRuleTests
{
    private static readonly string[] ChipProjects =
    [
        "FiveDo.Cpu",
        "FiveDo.Memory",
        "FiveDo.Madam",
        "FiveDo.Clio",
        "FiveDo.Dsp",
        "FiveDo.Sport",
        "FiveDo.Video",
        "FiveDo.Xbus",
        "FiveDo.Cdrom",
        "FiveDo.M2",
    ];

    private static readonly string[] RendererProjects =
    [
        "FiveDo.Video.OpenGL",
        "FiveDo.Video.Vulkan",
        "FiveDo.Video.Direct3D",
    ];

    private static readonly string[] AllowedRendererReferences =
    [
        "FiveDo.Core",
        "FiveDo.Video",
    ];

    private static readonly string[] PlatformReferences = ["FiveDo.Core"];

    private static readonly Regex DirectFilesystemPattern = new(
        @"\b(?:File|Directory)\.(?:Exists|ReadAll|ReadLines|WriteAll|AppendAll|Delete|Move|Copy|Open|Create|GetFiles|GetDirectories|Enumerate)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex GlobalSerilogPattern = new(
        @"\bSerilog\.Log\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex SerilogAliasUsingPattern = new(
        @"^\s*using Serilog;",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Multiline);

    [Fact]
    public void Core_HasNoProjectReferences()
    {
        IReadOnlyList<string> references = ReadProjectReferences("FiveDo.Core");

        Assert.Empty(references);
    }

    [Theory]
    [MemberData(nameof(ChipProjectNames))]
    public void ChipProject_ReferencesOnlyCore(string project)
    {
        IReadOnlyList<string> references = ReadProjectReferences(project);

        Assert.All(references, reference => Assert.Equal("FiveDo.Core", reference));
    }

    [Theory]
    [MemberData(nameof(RendererProjectNames))]
    public void RendererProject_ReferencesOnlyCoreAndVideo(string project)
    {
        string[] references = ReadProjectReferences(project);

        Assert.All(
            references,
            reference => Assert.Contains(reference, AllowedRendererReferences, StringComparer.Ordinal));
    }

    [Fact]
    public void Host_DoesNotReferenceFrontends()
    {
        string[] references = ReadProjectReferences("FiveDo.Host");

        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Cli", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Frontend.Avalonia", StringComparison.Ordinal));
    }

    [Fact]
    public void Machine_DoesNotReferenceRenderersOrFrontends()
    {
        string[] references = ReadProjectReferences("FiveDo.Machine");

        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Video.OpenGL", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Video.Vulkan", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Video.Direct3D", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Host", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Cli", StringComparison.Ordinal));
        Assert.DoesNotContain(references, value => string.Equals(value, "FiveDo.Frontend.Avalonia", StringComparison.Ordinal));
    }

    [Fact]
    public void Core_DoesNotReferenceThirdPartyRuntimePackages()
    {
        string[] packages = ReadPackageReferences("FiveDo.Core");

        Assert.Empty(packages);
    }

    [Fact]
    public void Platform_ReferencesOnlyCore()
    {
        string[] references = ReadProjectReferences("FiveDo.Platform");

        Assert.Equal(PlatformReferences, references, StringComparer.Ordinal);
    }

    [Fact]
    public void Core_ContainsNoDirectFilesystemOperations()
    {
        string root = Path.Combine(FindRepositoryRoot(), "src", "FiveDo.Core");
        string[] offenders = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => DirectFilesystemPattern.IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Source_ContainsNoDirectCallsToTheGlobalSerilogFacade()
    {
        string root = Path.Combine(FindRepositoryRoot(), "src");
        string[] offenders = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path =>
            {
                string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                return !relative.StartsWith("FiveDo.Diagnostics/Logging/", StringComparison.Ordinal);
            })
            .Where(path =>
            {
                string text = File.ReadAllText(path);
                return GlobalSerilogPattern.IsMatch(text) || SerilogAliasUsingPattern.IsMatch(text);
            })
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void SerilogPackages_AreReferencedOnlyByLoggingInfrastructureAndFrontendLogViewer()
    {
        string root = Path.Combine(FindRepositoryRoot(), "src");
        string[] allowed = ["FiveDo.Diagnostics", "FiveDo.Frontend.Avalonia"];
        string[] offenders = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !allowed.Any(project =>
                string.Equals(
                    Path.GetFileName(Path.GetDirectoryName(path)),
                    project,
                    StringComparison.OrdinalIgnoreCase)))
            .Where(path => File.ReadAllText(path).Contains(
                "<PackageReference Include=\"Serilog\"",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void CentralPackageVersions_DoNotDeclareUnusedDependencyInjection()
    {
        string props = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Directory.Packages.props"));

        Assert.DoesNotContain("Microsoft.Extensions.DependencyInjection", props, StringComparison.Ordinal);
    }

    public static IEnumerable<object[]> ChipProjectNames()
    {
        foreach (string project in ChipProjects)
        {
            yield return [project];
        }
    }

    public static IEnumerable<object[]> RendererProjectNames()
    {
        foreach (string project in RendererProjects)
        {
            yield return [project];
        }
    }

    private static string[] ReadProjectReferences(string projectName)
    {
        string path = FindProjectPath(projectName);
        return XDocument.Load(path)
            .Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .OfType<string>()
            .Select(value => Path.GetFileNameWithoutExtension(value.Replace('\\', '/')))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] ReadPackageReferences(string projectName)
    {
        string path = FindProjectPath(projectName);
        return XDocument.Load(path)
            .Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .OfType<string>()
            .Where(value => !string.Equals(value, "Meziantou.Analyzer", StringComparison.Ordinal)
                && !string.Equals(value, "Roslynator.Analyzers", StringComparison.Ordinal))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
    }

    private static string FindProjectPath(string projectName)
    {
        string directory = FindRepositoryRoot();
        string project = Path.Combine(directory, "src", projectName, projectName + ".csproj");
        if (File.Exists(project))
        {
            return project;
        }

        throw new FileNotFoundException(
            $"The architecture test could not find project '{projectName}'.",
            project);
    }

    private static string FindRepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(directory))
        {
            string solution = Path.Combine(directory, "5DO.sln");
            if (File.Exists(solution))
            {
                return directory;
            }

            directory = Path.GetDirectoryName(directory);
        }

        throw new DirectoryNotFoundException("The architecture test could not find the 5DO repository root.");
    }
}
