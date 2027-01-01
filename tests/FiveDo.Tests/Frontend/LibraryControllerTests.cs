using System.Collections.Generic;
using System.IO;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

public sealed class LibraryControllerTests
{
    [Fact]
    public void ApplyFilter_BeforeReadyReturnsEmptyPage()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        LibraryItem item = CreateItem("Game");
        try
        {
            LibraryPage page = controller.ApplyFilter(
                [item],
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);

            Assert.Empty(page.Items);
            Assert.Equal(0, controller.FilteredCount);
        }
        finally
        {
            item.Dispose();
        }
    }

    [Fact]
    public void ApplyFilter_FiltersSortsAndAppliesFacets()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        LibraryItem alpha = CreateItem("Alpha", genre: "Action", favorite: true);
        LibraryItem beta = CreateItem("Beta", genre: "Racing");
        LibraryItem gamma = CreateItem("Gamma", genre: "Action");
        LibraryItem[] items = [gamma, beta, alpha];
        try
        {
            LibraryPage all = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            Assert.Equal(["Alpha", "Beta", "Gamma"], Names(all.Items));

            controller.Facets = new LibraryFacets { Genre = "Action" };
            LibraryPage action = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            Assert.Equal(["Alpha", "Gamma"], Names(action.Items));

            LibraryPage favorite = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.Favorites,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            Assert.Equal(["Alpha"], Names(favorite.Items));

            controller.Facets = LibraryFacets.Empty;
            LibraryPage query = controller.ApplyFilter(
                items,
                "gam",
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            Assert.Equal(["Gamma"], Names(query.Items));
            Assert.False(controller.HasMore(query.Items.Count));
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void ApplyFilter_CapsFirstPageAndLoadMoreAddsRemainingItems()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(35);
        try
        {
            LibraryPage first = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);

            Assert.Equal(LibraryController.FirstPageSize, first.Items.Count);
            Assert.Equal(35, controller.FilteredCount);
            Assert.Equal("Game 001", first.Items[0].Name);
            Assert.Equal("Game 030", first.Items[^1].Name);
            Assert.True(controller.HasMore(first.Items.Count));

            LibraryPageLoad? next = controller.LoadMore(first.Items.Count);
            Assert.NotNull(next);
            Assert.Equal(5, next.Items.Count);
            Assert.Equal("Game 031", next.Items[0].Name);
            Assert.Equal("Game 035", next.Items[^1].Name);
            Assert.False(controller.HasMore(35));
            Assert.Null(controller.LoadMore(35));
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void ApplyFilter_DefersSelectionUntilItsPageLoads()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(35);
        try
        {
            LibraryItem selected = items[^1];
            LibraryPage first = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected);

            Assert.Equal(LibraryController.FirstPageSize, first.Items.Count);
            Assert.Same(selected, controller.PendingSelection);

            LibraryPageLoad? next = controller.LoadMore(first.Items.Count);
            Assert.NotNull(next);
            Assert.Same(selected, next.PendingSelectedItem);
            Assert.Null(controller.PendingSelection);

            LibraryPage reset = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                items[0]);
            Assert.Same(items[0], reset.Items[0]);
            Assert.Null(controller.PendingSelection);
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void ApplyFilter_ClearsPendingSelectionWhenSelectedItemIsFilteredOut()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        LibraryItem favorite = CreateItem("Favorite", favorite: true);
        LibraryItem plain = CreateItem("Plain", favorite: false);
        LibraryItem[] items = [favorite, plain];
        try
        {
            controller.DeferSelection(plain);
            controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.Favorites,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                plain);

            Assert.Null(controller.PendingSelection);
            Assert.Equal(1, controller.FilteredCount);
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void ApplyFilter_WithoutResetPreservesPreviousVisibleCount()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(120);
        try
        {
            LibraryPage preserved = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: false,
                previousVisibleCount: 80,
                selected: null);
            Assert.Equal(80, preserved.Items.Count);

            LibraryPage clamped = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: false,
                previousVisibleCount: 200,
                selected: null);
            Assert.Equal(120, clamped.Items.Count);
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void LoadMore_UsesOneHundredItemPagesAndRejectsInvalidCalls()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(140);
        try
        {
            LibraryPage first = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            Assert.Equal(30, first.Items.Count);

            LibraryPageLoad? second = controller.LoadMore(30);
            Assert.NotNull(second);
            Assert.Equal(LibraryController.PageSize, second.Items.Count);
            Assert.Equal("Game 031", second.Items[0].Name);
            Assert.Equal("Game 130", second.Items[^1].Name);

            LibraryPageLoad? third = controller.LoadMore(130);
            Assert.NotNull(third);
            Assert.Equal(10, third.Items.Count);
            Assert.Equal("Game 131", third.Items[0].Name);
            Assert.Equal("Game 140", third.Items[^1].Name);

            Assert.Null(controller.LoadMore(140));
            Assert.Null(controller.LoadMore(-1));
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void Clear_ResetsPagingAndSelectionButKeepsViewModeFacetsAndReadiness()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.CoverlessList);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(35);
        try
        {
            controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: items[^1]);
            Assert.NotNull(controller.PendingSelection);
            Assert.True(controller.IsReady);
            controller.Facets = new LibraryFacets { Genre = "Action" };

            controller.Clear();

            Assert.Equal(0, controller.FilteredCount);
            Assert.Null(controller.PendingSelection);
            Assert.Equal(0, controller.PageLoadMilliseconds);
            Assert.False(controller.HasMore(0));
            Assert.Null(controller.LoadMore(0));
            Assert.True(controller.IsReady);
            Assert.Equal(LibraryViewMode.CoverlessList, controller.ViewMode);
            Assert.Equal("Action", controller.Facets.Genre);
        }
        finally
        {
            DisposeAll(items);
        }
    }

    [Fact]
    public void SelectionSyncAndPendingSelectionStateTransitionsAreTracked()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        LibraryItem item = CreateItem("Game");
        try
        {
            Assert.False(controller.IsSyncingSelection);
            controller.BeginSelectionSync();
            Assert.True(controller.IsSyncingSelection);
            controller.EndSelectionSync();
            Assert.False(controller.IsSyncingSelection);

            controller.DeferSelection(item);
            Assert.Same(item, controller.PendingSelection);
            controller.ClearPendingSelection();
            Assert.Null(controller.PendingSelection);

            controller.ViewMode = LibraryViewMode.List;
            Assert.Equal(LibraryViewMode.List, controller.ViewMode);
        }
        finally
        {
            item.Dispose();
        }
    }

    [Fact]
    public void BeginLoadMore_HoldsReentrancyGuardUntilEndLoadMore()
    {
        var controller = new LibraryController(NullAppLogger.Instance, LibraryViewMode.Grid);
        controller.MarkReady();
        List<LibraryItem> items = CreateItems(35);
        try
        {
            LibraryPage first = controller.ApplyFilter(
                items,
                string.Empty,
                LibraryFilter.All,
                LibrarySort.Title,
                resetPage: true,
                previousVisibleCount: 0,
                selected: null);
            LibraryPageLoad? page = controller.BeginLoadMore(first.Items.Count);
            Assert.NotNull(page);
            Assert.Null(controller.BeginLoadMore(first.Items.Count));

            controller.EndLoadMore();
            Assert.NotNull(controller.BeginLoadMore(first.Items.Count));
            controller.EndLoadMore();
        }
        finally
        {
            DisposeAll(items);
        }
    }

    private static LibraryItem CreateItem(
        string name,
        string genre = "",
        bool favorite = false)
    {
        var entry = new GameLibraryEntry(
            Path.Combine(Path.GetTempPath(), "5do-library-controller", $"{name}.iso"),
            "ISO",
            1,
            "ABCD1234",
            name,
            Known: true,
            Error: string.Empty)
        {
            Genre = genre,
            Favorite = favorite,
        };
        return new LibraryItem(entry, NullAppLogger.Instance);
    }

    private static List<LibraryItem> CreateItems(int count)
    {
        var items = new List<LibraryItem>(count);
        for (var index = 1; index <= count; index++)
        {
            items.Add(CreateItem($"Game {index:D3}"));
        }

        return items;
    }

    private static string[] Names(IReadOnlyList<LibraryItem> items)
    {
        var names = new string[items.Count];
        for (var index = 0; index < items.Count; index++)
        {
            names[index] = items[index].Name;
        }

        return names;
    }

    private static void DisposeAll(IEnumerable<LibraryItem> items)
    {
        foreach (LibraryItem item in items)
        {
            item.Dispose();
        }
    }
}
