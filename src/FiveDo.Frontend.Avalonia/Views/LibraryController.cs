using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>One filtered/sorted library page ready to bind into the visible collection.</summary>
/// <param name="Items">Items on the page, in display order.</param>
internal sealed record LibraryPage(IReadOnlyList<LibraryItem> Items);

/// <summary>One incremental page loaded after the initial library page.</summary>
/// <param name="Items">Items added by this page.</param>
/// <param name="PendingSelectedItem">
/// Deferred selection item when this page contains it; otherwise <see langword="null"/>.
/// </param>
internal sealed record LibraryPageLoad(
    IReadOnlyList<LibraryItem> Items,
    LibraryItem? PendingSelectedItem);

/// <summary>
/// Owns library filter/sort/pagination state, facet and view-mode selection, deferred
/// selection, and selection-sync guards for the desktop shell.
/// </summary>
/// <remarks>
/// The window owns the Avalonia collections and controls; this controller returns the
/// page contents and selection bookkeeping so the UI can update bindings without keeping
/// the query/paging state in the window itself.
/// </remarks>
internal sealed class LibraryController
{
    internal const int FirstPageSize = 30;
    internal const int PageSize = 100;

    private readonly IAppLogger _logger;
    private List<LibraryItem> _filteredItems = [];
    private LibraryItem? _pendingSelection;
    private long _pageLoadMilliseconds;
    private bool _loadingPage;

    /// <summary>Initializes the library controller for the configured view mode.</summary>
    /// <param name="logger">Logger for filter and paging diagnostics.</param>
    /// <param name="viewMode">Initial library view mode.</param>
    public LibraryController(IAppLogger logger, LibraryViewMode viewMode)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        ViewMode = viewMode;
    }

    /// <summary>Gets or sets the active library view mode.</summary>
    public LibraryViewMode ViewMode { get; set; }

    /// <summary>Gets or sets the active metadata facets.</summary>
    public LibraryFacets Facets { get; set; } = LibraryFacets.Empty;

    /// <summary>Gets a value indicating whether initial library wiring has completed.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Gets a value indicating whether selection synchronization is in progress.</summary>
    public bool IsSyncingSelection { get; private set; }

    /// <summary>Gets the current filtered and sorted item list.</summary>
    public IReadOnlyList<LibraryItem> FilteredItems => _filteredItems;

    /// <summary>Gets the number of items after applying the current filter.</summary>
    public int FilteredCount => _filteredItems.Count;

    /// <summary>Gets the item selected while waiting for its page to load.</summary>
    public LibraryItem? PendingSelection => _pendingSelection;

    /// <summary>Gets the accumulated first-page and incremental page load time.</summary>
    public long PageLoadMilliseconds => _pageLoadMilliseconds;

    /// <summary>Marks the library UI ready to filter and paginate.</summary>
    public void MarkReady()
    {
        IsReady = true;
    }

    /// <summary>Starts a UI selection-sync block.</summary>
    public void BeginSelectionSync()
    {
        IsSyncingSelection = true;
    }

    /// <summary>Ends a UI selection-sync block.</summary>
    public void EndSelectionSync()
    {
        IsSyncingSelection = false;
    }

    /// <summary>Clears any deferred selection.</summary>
    public void ClearPendingSelection()
    {
        _pendingSelection = null;
    }

    /// <summary>Defers selecting an item until its page is loaded.</summary>
    /// <param name="item">Item to select when it becomes visible.</param>
    public void DeferSelection(LibraryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _pendingSelection = item;
    }

    /// <summary>
    /// Applies the current query, filter, sort, and facets and returns the first or
    /// preserved page of items.
    /// </summary>
    /// <param name="allGames">Full decorated library item list.</param>
    /// <param name="query">Search text.</param>
    /// <param name="filter">Collection filter.</param>
    /// <param name="sort">Sort order.</param>
    /// <param name="resetPage">Whether to reset to the initial page size.</param>
    /// <param name="previousVisibleCount">Number of items currently visible before refiltering.</param>
    /// <param name="selected">Currently selected item, if any, used for deferred selection.</param>
    /// <returns>The page items to bind into the visible collection.</returns>
    public LibraryPage ApplyFilter(
        IReadOnlyList<LibraryItem> allGames,
        string query,
        LibraryFilter filter,
        LibrarySort sort,
        bool resetPage,
        int previousVisibleCount,
        LibraryItem? selected)
    {
        ArgumentNullException.ThrowIfNull(allGames);
        ArgumentNullException.ThrowIfNull(query);
        if (!IsReady)
        {
            return new LibraryPage([]);
        }

        var stopwatch = Stopwatch.StartNew();
        var visible = allGames
            .Where(item => LibraryQuery.Matches(item.Entry, query, filter, Facets))
            .ToList();
        visible.Sort((left, right) => LibraryQuery.Compare(left.Entry, right.Entry, sort));
        _filteredItems = visible;

        int pageCount = resetPage
            ? Math.Min(FirstPageSize, visible.Count)
            : Math.Clamp(Math.Max(previousVisibleCount, FirstPageSize), 0, visible.Count);
        var pageItems = new List<LibraryItem>(pageCount);
        for (var index = 0; index < pageCount; index++)
        {
            pageItems.Add(visible[index]);
        }

        _pendingSelection = null;
        if (selected is not null && !pageItems.Contains(selected) && visible.Contains(selected))
        {
            _pendingSelection = selected;
        }

        if (resetPage)
        {
            _pageLoadMilliseconds = stopwatch.ElapsedMilliseconds;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library first page: {Page} of {Visible} items in {ElapsedMs} ms.",
                pageCount,
                visible.Count,
                stopwatch.ElapsedMilliseconds);
        }

        if (stopwatch.ElapsedMilliseconds >= 25)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(
                "Library filter: {Visible} visible of {Total} items in {ElapsedMs} ms.",
                pageItems.Count,
                allGames.Count,
                stopwatch.ElapsedMilliseconds);
        }

        return new LibraryPage(pageItems);
    }

    /// <summary>Gets a value indicating whether more filtered items remain to be paged in.</summary>
    /// <param name="visibleCount">Number of items currently shown.</param>
    /// <returns><see langword="true"/> when another page can be loaded.</returns>
    public bool HasMore(int visibleCount)
    {
        return visibleCount < _filteredItems.Count;
    }

    /// <summary>Loads the next incremental page of filtered items.</summary>
    /// <param name="currentVisibleCount">Number of items currently shown.</param>
    /// <returns>The page to append, or <see langword="null"/> when no page is available.</returns>
    public LibraryPageLoad? LoadMore(int currentVisibleCount)
    {
        LibraryPageLoad? page = BeginLoadMore(currentVisibleCount);
        if (page is not null)
        {
            EndLoadMore();
        }

        return page;
    }

    /// <summary>
    /// Loads the next incremental page and holds the reentrancy guard until
    /// <see cref="EndLoadMore"/> is called by the UI after applying the page.
    /// </summary>
    /// <param name="currentVisibleCount">Number of items currently shown.</param>
    /// <returns>The page to append, or <see langword="null"/> when no page is available.</returns>
    public LibraryPageLoad? BeginLoadMore(int currentVisibleCount)
    {
        if (!IsReady
            || _loadingPage
            || currentVisibleCount < 0
            || !HasMore(currentVisibleCount))
        {
            return null;
        }

        _loadingPage = true;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            int start = currentVisibleCount;
            int end = Math.Min(start + PageSize, _filteredItems.Count);
            var items = new List<LibraryItem>(end - start);
            LibraryItem? pendingSelectedItem = null;
            for (var index = start; index < end; index++)
            {
                LibraryItem item = _filteredItems[index];
                items.Add(item);
                if (ReferenceEquals(item, _pendingSelection))
                {
                    pendingSelectedItem = item;
                    _pendingSelection = null;
                }
            }

            int visibleCount = start + items.Count;
            _pageLoadMilliseconds += stopwatch.ElapsedMilliseconds;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library page loaded: {Added} new items, {Visible} of {Filtered} visible in {ElapsedMs} ms.",
                items.Count,
                visibleCount,
                _filteredItems.Count,
                stopwatch.ElapsedMilliseconds);
            if (!HasMore(visibleCount))
            {
                _logger.ForCategory(LogCategory.Storage).Information(
                    "Library staged load completed: {Visible} visible items in {ElapsedMs} ms of page work.",
                    visibleCount,
                    _pageLoadMilliseconds);
            }

            return new LibraryPageLoad(items, pendingSelectedItem);
        }
        catch
        {
            _loadingPage = false;
            throw;
        }
    }

    /// <summary>Releases the guard acquired by <see cref="BeginLoadMore"/>.</summary>
    public void EndLoadMore()
    {
        _loadingPage = false;
    }

    /// <summary>Clears filtered items, deferred selection, and page timing state.</summary>
    public void Clear()
    {
        _pendingSelection = null;
        _filteredItems = [];
        _pageLoadMilliseconds = 0;
        _loadingPage = false;
    }
}
