using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace FiveDo.Tests.Frontend;

/// <summary>
/// Guards the three desktop library layouts: the cover-card grid, the compact list with
/// thumbnails, and the coverless text-only list.
/// </summary>
public sealed class LibraryViewModesTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void MainWindow_DefinesGridListAndCoverlessListSelectors()
    {
        XDocument document = LoadMainWindow();
        string[] listNames = ["GridLibraryList", "ListLibraryList", "CoverlessListLibraryList"];
        foreach (var name in listNames)
        {
            XElement list = FindByXName(document, "ListBox", name);
            Assert.Equal("OnLibrarySelectionChanged", (string?)list.Attribute("SelectionChanged"));
            Assert.Equal("OnLibraryDoubleTapped", (string?)list.Attribute("DoubleTapped"));
            Assert.Equal("OnLibraryKeyDown", (string?)list.Attribute("KeyDown"));
        }

        Assert.Equal("OnGridView", (string?)FindByXName(document, "Button", "GridViewButton").Attribute("Click"));
        Assert.Equal("OnListView", (string?)FindByXName(document, "Button", "ListViewButton").Attribute("Click"));
        Assert.Equal(
            "OnCoverlessListView",
            (string?)FindByXName(document, "Button", "CoverlessListViewButton").Attribute("Click"));
        Assert.Equal(
            "OnGridView",
            (string?)FindByXName(document, "MenuItem", "GridModeMenuItem").Attribute("Click"));
        Assert.Equal(
            "OnListView",
            (string?)FindByXName(document, "MenuItem", "ListModeMenuItem").Attribute("Click"));
        Assert.Equal(
            "OnCoverlessListView",
            (string?)FindByXName(document, "MenuItem", "CoverlessListModeMenuItem").Attribute("Click"));
    }

    [Fact]
    public void CoverlessListTemplate_HasNoCoverImageOrCoverBinding()
    {
        XDocument document = LoadMainWindow();
        XElement coverless = FindByXName(document, "ListBox", "CoverlessListLibraryList");
        Assert.DoesNotContain(
            coverless.Descendants(),
            element => string.Equals(element.Name.LocalName, "Image", StringComparison.Ordinal));
        Assert.DoesNotContain(
            coverless.Descendants(),
            element => element.Attributes().Any(attribute =>
                attribute.Value.Contains("{Binding Cover", StringComparison.Ordinal)
                || attribute.Value.Contains("coverFrame", StringComparison.Ordinal)));

        XElement list = FindByXName(document, "ListBox", "ListLibraryList");
        Assert.Contains(
            list.Descendants(),
            element => string.Equals(element.Name.LocalName, "Image", StringComparison.Ordinal)
                && string.Equals((string?)element.Attribute("Source"), "{Binding Cover}", StringComparison.Ordinal));
    }

    private static XElement FindByXName(XDocument document, string localName, string name)
    {
        return document
            .Descendants()
            .Single(element => string.Equals(element.Name.LocalName, localName, StringComparison.Ordinal)
                && string.Equals((string?)element.Attribute(Xaml + "Name"), name, StringComparison.Ordinal));
    }

    private static XDocument LoadMainWindow()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "5DO.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new DirectoryNotFoundException("The 5DO repository root could not be located.");
        }

        return XDocument.Load(Path.Combine(
            directory.FullName,
            "src",
            "FiveDo.Frontend.Avalonia",
            "Views",
            "MainWindow.axaml"));
    }
}
