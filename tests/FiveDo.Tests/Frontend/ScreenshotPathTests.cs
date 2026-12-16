using System;
using System.IO;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

public sealed class ScreenshotPathTests
{
    [Fact]
    public void ResolveUniquePath_DoesNotOverwriteAnExistingScreenshot()
    {
        using var directory = new TempDirectory();
        const string baseName = "AutoBahn Tokio-20261213-235959999-f007099";

        var first = MainWindow.ResolveUniquePath(directory.Path, baseName, ".png");
        File.WriteAllText(first, "first");
        var second = MainWindow.ResolveUniquePath(directory.Path, baseName, ".png");
        File.WriteAllText(second, "second");
        var third = MainWindow.ResolveUniquePath(directory.Path, baseName, ".png");

        Assert.EndsWith($"{baseName}.png", first, StringComparison.Ordinal);
        Assert.EndsWith($"{baseName}-2.png", second, StringComparison.Ordinal);
        Assert.EndsWith($"{baseName}-3.png", third, StringComparison.Ordinal);
        Assert.Equal("first", File.ReadAllText(first));
        Assert.Equal("second", File.ReadAllText(second));

        const string orphanBase = "AutoBahn Tokio-20261215-000000000-f007100";
        File.WriteAllText(Path.Combine(directory.Path, orphanBase + "-native.png"), "orphan");
        var withOrphan = MainWindow.ResolveUniquePath(directory.Path, orphanBase, ".png");
        Assert.EndsWith($"{orphanBase}-2.png", withOrphan, StringComparison.Ordinal);
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-screenshot-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort test cleanup.
            }
        }
    }
}
