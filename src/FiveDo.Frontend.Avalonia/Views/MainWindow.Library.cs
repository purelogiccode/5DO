using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Localization;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Library scanning, filtering, paging, view modes, metadata details, favorites, and cover management.
/// </summary>
public partial class MainWindow
{
    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnManageLibraryDataAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ManageLibraryDataAsync, "managing game data");
    }

    private async Task ManageLibraryDataAsync()
    {
        LibraryItem? item = SelectedLibraryItem();
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        GameLibraryEntry entry = _libraryMetadata.Apply(_libraryState.Apply(item.Entry));
        var service = new GameDataService(GameDataOptions.FromSettings(_settings));
        var window = new GameDataWindow(
            service,
            GameDataGame.FromEntry(entry),
            _allGames.Select(candidate => GameDataGame.FromEntry(candidate.Entry)));
        await window.ShowDialog(this).ConfigureAwait(true);
        if (service.ConsumeSettingsChanged())
        {
            SettingsPersistence.Save(_settings);
        }

        if (window.ConsumeChanged())
        {
            LibraryState fresh = LibraryStateStore.Load();
            _libraryState.Games = fresh.Games;
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
            RefreshLibraryDecorations();
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryFiltersAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowLibraryFiltersAsync, "editing library filters");
    }

    private async Task ShowLibraryFiltersAsync()
    {
        LibraryFacetOptions options = LibraryFacetOptions.Create(
            _allGames.Select(item => item.Entry),
            _libraryState.AllCollections());
        var window = new LibraryFiltersWindow(options, _libraryController.Facets);
        LibraryFacets? result = await window.ShowDialog<LibraryFacets?>(this).ConfigureAwait(true);
        if (result is null)
        {
            return;
        }

        _libraryController.Facets = result;
        var filters = Localizer.Translate("ui.filters");
        LibraryFiltersButton.Content = result.IsEmpty ? filters : $"{filters} ({result.Count})";
        ApplyLibraryFilter();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryDetailsAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowLibraryDetailsAsync, "showing game details");
    }

    private async Task ShowLibraryDetailsAsync()
    {
        LibraryItem? item = SelectedLibraryItem();
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        await ShowLibraryDetailsForAsync(item).ConfigureAwait(true);
    }

    private async Task ShowLibraryDetailsForAsync(LibraryItem item)
    {
        var window = new GameDetailsWindow(
            item,
            _libraryState,
            _settings.ResolveLibraryMetadataPath(),
            _settings.SaveDirectory,
            _settings.ResolveScreenshotDirectory(),
            _settings.SaveSlotCount,
            _allGames.Select(candidate => candidate.Entry),
            _settings.CreateRetroAchievementsSettings(),
            _settings);
        bool boot = await window.ShowDialog<bool>(this).ConfigureAwait(true);
        bool organizationChanged = window.ConsumeOrganizationChanged();
        bool metadataChanged = window.ConsumeMetadataChanged();
        if (organizationChanged)
        {
            LibraryStateStore.Save(_libraryState);
        }

        if (metadataChanged)
        {
            _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
        }

        if (organizationChanged || metadataChanged)
        {
            RefreshLibraryDecorations();
        }

        if (boot && item.Entry.IsM2)
        {
            await OpenM2FromLibraryAsync(item.Entry).ConfigureAwait(true);
            return;
        }

        if (boot)
        {
            (string? playPath, IReadOnlyList<string>? playlistPaths) = window.ConsumePlayback();
            string bootPath = playPath ?? item.Path;
            if (playlistPaths is { Count: > 1 })
            {
                string[] paths = playlistPaths.ToArray();
                var entries = paths
                    .Select(path => new DiscPlaylistEntry(
                        path,
                        Path.GetFileNameWithoutExtension(path)))
                    .ToArray();
                DiscPlaylist playlist = DiscPlaylist.Create(entries);
                int selected = Array.FindIndex(
                    paths,
                    path => string.Equals(path, bootPath, StringComparison.OrdinalIgnoreCase));
                playlist.Select(Math.Max(0, selected));
                if (OpenDiscPath(
                        bootPath,
                        autoStart: true,
                        preservePlaylist: true,
                        loadManualSlot: true))
                {
                    _playlist = playlist;
                    _playlistPath = null;
                    ShowOsd(
                        $"Loaded {playlist.Count}-disc set: {Path.GetFileNameWithoutExtension(bootPath)}.",
                        OsdSeverity.Success);
                }
            }
            else
            {
                OpenDiscPath(bootPath, autoStart: true, loadManualSlot: true);
            }
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRandomGame(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_libraryController.FilteredCount == 0)
        {
            StatusText.Text = "No games are available to choose from.";
            return;
        }

        LibraryItem item = _libraryController.FilteredItems[
            Random.Shared.Next(_libraryController.FilteredCount)];
        AsyncEvent.Run(() => ShowLibraryDetailsForAsync(item), "showing a random game");
    }

    private async Task EditGameMetadataAsync()
    {
        if (string.IsNullOrWhiteSpace(_gameId) && string.IsNullOrWhiteSpace(_settings.DiscPath))
        {
            ShowOsd("Open a disc before editing metadata.", OsdSeverity.Warning);
            return;
        }

        var window = new GameMetadataWindow(
            _gameId,
            _settings.DiscPath,
            _settings.ResolveLibraryMetadataPath(),
            _gameName,
            _libraryState);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        if (window.ConsumeNotesChanged())
        {
            LibraryStateStore.Save(_libraryState);
        }

        _libraryMetadata = LibraryMetadataCatalog.Load(_settings.ResolveLibraryMetadataPath());
        RefreshLibraryDecorations();
        if (_settings.LibraryFolders.Count > 0)
        {
            await RefreshLibraryAsync().ConfigureAwait(true);
        }

        ShowOsd("Game metadata saved.", OsdSeverity.Success);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnAddFolderAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(AddFolderAsync, "adding a game folder");
    }

    private async Task AddFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Add a game folder",
            AllowMultiple = true,
        }).ConfigureAwait(true);

        var added = false;
        foreach (var folder in folders)
        {
            var path = folder.TryGetLocalPath();
            if (path is null || _settings.LibraryFolders.Any(existing =>
                    string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            _settings.LibraryFolders.Add(path);
            added = true;
        }

        if (added)
        {
            SettingsPersistence.Save(_settings);
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
        else if (folders.Count > 0)
        {
            StatusText.Text = "That folder is already in the game library.";
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(RefreshLibraryAsync, "refreshing the game library");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnVerifyLibraryHealthAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(VerifyLibraryHealthAsync, "verifying library disc health");
    }

    private async Task VerifyLibraryHealthAsync()
    {
        List<GameLibraryEntry> entries = _allGames
            .Select(item => item.Entry)
            .Where(entry => !entry.Pending)
            .ToList();
        if (entries.Count == 0)
        {
            StatusText.Text = "Add a game folder before verifying discs.";
            return;
        }

        RedumpDat? dat = null;
        var datPath = _settings.ResolveDiscDatPath();
        if (datPath.Length == 0)
        {
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a Redump/No-Intro DAT (cancel to check readability only)",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("DAT or XML") { Patterns = ["*.dat", "*.xml"] },
                ],
            }).ConfigureAwait(true);
            var chosen = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (!string.IsNullOrWhiteSpace(chosen))
            {
                _settings.DiscDatPath = chosen;
                SettingsPersistence.Save(_settings);
                datPath = chosen;
            }
        }

        if (datPath.Length > 0)
        {
            try
            {
                dat = await Task.Run(() => RedumpDat.Load(datPath)).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or InvalidDataException
                or ArgumentException
                or NotSupportedException)
            {
                _logger.ForCategory(LogCategory.Host).Debug(
                    exception,
                    "The disc DAT could not be read for library health verification.");
                StatusText.Text = $"The DAT could not be read: {exception.Message}";
                return;
            }
        }

        var progress = new Progress<LibraryHealthProgress>(value =>
        {
            StatusText.Text = $"Verifying discs... {value.Completed} of {value.Total}: {Path.GetFileName(value.Path)}";
        });
        try
        {
            IReadOnlyList<DiscHealthRecord> records = await Task.Run(
                () => LibraryHealthVerifier.VerifyAll(entries, dat, progress),
                CancellationToken.None).ConfigureAwait(true);
            foreach (DiscHealthRecord record in records)
            {
                _discHealth.Set(record);
            }

            _discHealth.RemoveMissingFiles();
            DiscHealthCacheStore.Save(_discHealth);
            RefreshLibraryDecorations();
            var summary = _discHealth.Summarize(entries);
            StatusText.Text = dat is null
                ? $"Health check complete without a DAT: {summary.Text}."
                : $"Health check complete: {summary.Text}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidDataException)
        {
            _logger.Debug(exception, "Disc health verification failed.");
            StatusText.Text = $"Disc health verification failed: {exception.Message}";
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnExit(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        Close();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _ = e;
        _ = sender;
        ApplyLibraryFilter();
    }

    private void OnIconSizeChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        ApplyLibraryCardSize(e.NewValue);
        _settings.LibraryCardSize = Math.Round(e.NewValue);
    }

    private void ApplyLibraryCardSize(double value)
    {
        var width = Math.Round(value);
        Resources["LibraryCardWidth"] = width;
        Resources["LibraryCardImageHeight"] = Math.Max(80, width - 14);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnGridView(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SetLibraryMode(LibraryViewMode.Grid);
        PersistLibraryViewMode();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnListView(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SetLibraryMode(LibraryViewMode.List);
        PersistLibraryViewMode();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnCoverlessListView(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        SetLibraryMode(LibraryViewMode.CoverlessList);
        PersistLibraryViewMode();
    }

    private void PersistLibraryViewMode()
    {
        if (_settings.LibraryViewMode == _libraryController.ViewMode)
        {
            return;
        }

        _settings.LibraryViewMode = _libraryController.ViewMode;
        if (!SettingsPersistence.Save(_settings))
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Library view preference could not be saved; check the data folder permissions.");
        }
    }

    private void SetLibraryMode(LibraryViewMode mode)
    {
        _libraryController.ViewMode = mode;
        var grid = mode == LibraryViewMode.Grid;
        var list = mode == LibraryViewMode.List;
        var coverless = mode == LibraryViewMode.CoverlessList;
        GridLibraryList.IsVisible = grid;
        ListLibraryList.IsVisible = list;
        CoverlessListLibraryList.IsVisible = coverless;
        GridModeMenuItem.IsChecked = grid;
        ListModeMenuItem.IsChecked = list;
        CoverlessListModeMenuItem.IsChecked = coverless;
        GridViewButton.Classes.Set("active", grid);
        ListViewButton.Classes.Set("active", list);
        CoverlessListViewButton.Classes.Set("active", coverless);
        if (SelectedLibraryItem() is { } selected)
        {
            SelectLibraryItem(selected);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibrarySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _ = e;
        if (_libraryController.IsSyncingSelection || sender is not ListBox source)
        {
            return;
        }

        if (source.SelectedItem is not LibraryItem item)
        {
            LibraryDetailsButton.IsEnabled = false;
            return;
        }

        if (!ReferenceEquals(_libraryController.PendingSelection, item))
        {
            _libraryController.ClearPendingSelection();
        }

        _libraryController.BeginSelectionSync();
        if (!ReferenceEquals(source, GridLibraryList))
        {
            GridLibraryList.SelectedItem = item;
        }

        if (!ReferenceEquals(source, ListLibraryList))
        {
            ListLibraryList.SelectedItem = item;
        }

        if (!ReferenceEquals(source, CoverlessListLibraryList))
        {
            CoverlessListLibraryList.SelectedItem = item;
        }

        _libraryController.EndSelectionSync();
        UpdateSelectedStatus(item);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryDoubleTapped(object? sender, TappedEventArgs e)
    {
        _ = e;
        BootLibrarySelection((sender as ListBox)?.SelectedItem as LibraryItem);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var item = (sender as ListBox)?.SelectedItem as LibraryItem;
            BootLibrarySelection(item);
            e.Handled = true;
        }
    }

    private void BootLibrarySelection(LibraryItem? item)
    {
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        if (item.Entry.IsM2)
        {
            AsyncEvent.Run(() => OpenM2FromLibraryAsync(item.Entry), "opening a 3DO M2 game", _logger);
            return;
        }

        OpenDiscPath(item.Path, autoStart: true, loadManualSlot: true);
    }

    private LibraryItem? SelectedLibraryItem()
    {
        LibraryItem? item = _libraryController.ViewMode switch
        {
            LibraryViewMode.Grid => GridLibraryList.SelectedItem as LibraryItem,
            LibraryViewMode.List => ListLibraryList.SelectedItem as LibraryItem,
            LibraryViewMode.CoverlessList => CoverlessListLibraryList.SelectedItem as LibraryItem,
            _ => null,
        };
        return item
            ?? GridLibraryList.SelectedItem as LibraryItem
            ?? ListLibraryList.SelectedItem as LibraryItem
            ?? CoverlessListLibraryList.SelectedItem as LibraryItem;
    }

    private void SelectLibraryItem(LibraryItem item)
    {
        _libraryController.BeginSelectionSync();
        GridLibraryList.SelectedItem = item;
        ListLibraryList.SelectedItem = item;
        CoverlessListLibraryList.SelectedItem = item;
        _libraryController.EndSelectionSync();
        UpdateSelectedStatus(item);
    }

    private void UpdateSelectedStatus(LibraryItem item)
    {
        LibraryDetailsButton.IsEnabled = true;
        StatusText.Text = string.IsNullOrWhiteSpace(item.Entry.Error)
            ? $"{item.Name} · {item.Format} · {item.SectorText}"
            : $"{item.Name} · {item.Entry.Error}";
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryViewChanged(object? sender, SelectionChangedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_libraryController.IsReady)
        {
            ApplyLibraryFilter();
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnToggleFavorite(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path })
        {
            return;
        }

        LibraryItem? item = _allGames.FirstOrDefault(candidate =>
            string.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return;
        }

        var favorite = _libraryState.ToggleFavorite(item.Entry.GameId, item.Path);
        LibraryStateStore.Save(_libraryState);
        item.Update(DecorateEntry(item.Entry));
        ApplyLibraryFilter(resetPage: false);
        StatusText.Text = favorite
            ? $"{item.Name} added to favorites."
            : $"{item.Name} removed from favorites.";
        e.Handled = true;
    }

    private void ApplyLibraryFilter(bool resetPage = true)
    {
        if (!_libraryController.IsReady)
        {
            return;
        }

        var query = SearchBox.Text?.Trim() ?? string.Empty;
        LibraryFilter filter = CurrentLibraryFilter();
        LibrarySort sort = CurrentLibrarySort();
        LibraryItem? selected = SelectedLibraryItem();
        LibraryPage page = _libraryController.ApplyFilter(
            _allGames,
            query,
            filter,
            sort,
            resetPage,
            _visibleGames.Count,
            selected);

        _visibleGames.Clear();
        foreach (LibraryItem item in page.Items)
        {
            _visibleGames.Add(item);
        }

        _libraryController.BeginSelectionSync();
        if (selected is not null && _visibleGames.Contains(selected))
        {
            GridLibraryList.SelectedItem = selected;
            ListLibraryList.SelectedItem = selected;
            CoverlessListLibraryList.SelectedItem = selected;
        }
        else
        {
            GridLibraryList.SelectedItem = null;
            ListLibraryList.SelectedItem = null;
            CoverlessListLibraryList.SelectedItem = null;
        }

        _libraryController.EndSelectionSync();

        var hasGames = _allGames.Count > 0;
        var hasVisible = _libraryController.FilteredCount > 0;
        EmptyLibraryPanel.IsVisible = !hasVisible;
        if (!hasGames)
        {
            EmptyLibraryTitle.Text = "No games found";
            EmptyLibraryText.Text = _settings.LibraryFolders.Count == 0
                ? "Add a folder that contains ISO, BIN, CUE, CHD, CDI, NRG, MDS, CCD, ZIP, or 7z images."
                : "No supported disc images were found in the configured folders.";
        }
        else if (!hasVisible)
        {
            EmptyLibraryTitle.Text = "No matching games";
            EmptyLibraryText.Text = query.Length > 0
                ? $"No game matches \"{query}\"."
                : !_libraryController.Facets.IsEmpty
                    ? "No game matches the selected filters."
                    : filter == LibraryFilter.Hidden
                        ? "No hidden games."
                        : filter == LibraryFilter.Favorites
                            ? "No favorites yet. Select a game and click the star."
                            : filter == LibraryFilter.CompatibilityPlayable
                                ? "No game carries a playable compatibility grade."
                                : filter == LibraryFilter.CompatibilityUnplayable
                                    ? "No game carries an unplayable compatibility grade."
                                    : filter == LibraryFilter.CompatibilityUnknown
                                        ? "Every game has a compatibility grade."
                                        : "No game matches the selected collection.";
        }

        UpdateLibraryCountText(query, filter);
    }

    private void UpdateLibraryCountText()
    {
        UpdateLibraryCountText(
            SearchBox.Text?.Trim() ?? string.Empty,
            CurrentLibraryFilter());
    }

    private void UpdateLibraryCountText(string query, LibraryFilter filter)
    {
        var narrowed = query.Length > 0 || filter != LibraryFilter.All || !_libraryController.Facets.IsEmpty;
        LibraryCountText.Text = _allGames.Count == 0
            ? "0 games"
            : narrowed
                ? $"{CountLabel(_libraryController.FilteredCount)} of {CountLabel(_allGames.Count)}"
                : _libraryImageCount > _allGames.Count
                    ? $"{CountLabel(_allGames.Count)} \u00b7 {_libraryImageCount:N0} images"
                    : CountLabel(_allGames.Count);
    }

    private bool HasMoreLibraryItems => _libraryController.HasMore(_visibleGames.Count);

    private void OnLibraryScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!_libraryController.IsReady || !HasMoreLibraryItems)
        {
            return;
        }

        ScrollViewer? scrollViewer = e.Source as ScrollViewer;
        if (scrollViewer is null && sender is Control control)
        {
            scrollViewer = control.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        }

        if (scrollViewer is null || scrollViewer.Viewport.Height <= 0 || scrollViewer.Extent.Height <= 0)
        {
            return;
        }

        double remaining = scrollViewer.Extent.Height
            - (scrollViewer.Offset.Y + scrollViewer.Viewport.Height);
        double threshold = Math.Max(160, scrollViewer.Viewport.Height * 0.5);
        if (remaining <= threshold)
        {
            LoadMoreLibraryItems();
        }
    }

    private void LoadMoreLibraryItems()
    {
        LibraryPageLoad? page = _libraryController.BeginLoadMore(_visibleGames.Count);
        if (page is null)
        {
            return;
        }

        try
        {
            foreach (LibraryItem item in page.Items)
            {
                _visibleGames.Add(item);
                if (ReferenceEquals(item, page.PendingSelectedItem))
                {
                    SelectLibraryItem(item);
                }
            }

            UpdateLibraryCountText();
        }
        finally
        {
            _libraryController.EndLoadMore();
        }
    }

    private LibraryFilter CurrentLibraryFilter()
    {
        return ParseLibraryTag(LibraryFilterBox.SelectedItem, LibraryFilter.All);
    }

    private LibrarySort CurrentLibrarySort()
    {
        return ParseLibraryTag(LibrarySortBox.SelectedItem, LibrarySort.Title);
    }

    private static T ParseLibraryTag<T>(object? selectedItem, T fallback)
        where T : struct, Enum
    {
        return selectedItem is ComboBoxItem { Tag: string tag }
               && Enum.TryParse(tag, ignoreCase: true, out T value)
               && Enum.IsDefined(value)
            ? value
            : fallback;
    }

    private GameLibraryEntry DecorateEntry(GameLibraryEntry entry)
    {
        return LibraryPatches.Apply(
            LibraryCompatibility.Apply(
                _discHealth.Apply(_libraryMetadata.Apply(_libraryState.Apply(entry)))),
            _settings);
    }

    private void RefreshLibraryDecorations()
    {
        foreach (LibraryItem item in _allGames)
        {
            item.Update(DecorateEntry(item.Entry));
        }

        if (_libraryController.IsReady)
        {
            ApplyLibraryFilter(resetPage: false);
        }

        RefreshContinueShelf();
    }

    /// <summary>
    /// Rebuilds the Continue shelf from the decorated library entries and the current save
    /// directory. The first button resumes the most recently played game from its newest
    /// manual slot or the rolling autosave.
    /// </summary>
    private void RefreshContinueShelf()
    {
        ContinueShelfPanel.Children.Clear();
        IReadOnlyList<ContinueEntry> entries = _libraryController.IsReady
            ? ContinueShelf.Build(
                _allGames.Select(item => item.Entry),
                _settings.SaveDirectory,
                _settings.SaveSlotCount)
            : [];
        ContinueShelfBorder.IsVisible = entries.Count > 0;
        foreach (ContinueEntry entry in entries)
        {
            var button = new Button
            {
                Content = entry.Entry.Name,
                Tag = entry,
                Padding = new Thickness(10, 5),
                MaxWidth = 240,
            };
            ToolTip.SetTip(button, entry.ContinueTip);
            button.Click += OnContinueGame;
            button.ContextFlyout = BuildLibraryContextFlyout(entry.Entry);
            ContinueShelfPanel.Children.Add(button);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnLibraryItemContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: LibraryItem item } control)
        {
            return;
        }

        SelectLibraryItem(item);
        MenuFlyout flyout = BuildLibraryContextFlyout(item.Entry);
        flyout.ShowAt(control, showAtPointer: true);
        e.Handled = true;
    }

    private MenuFlyout BuildLibraryContextFlyout(GameLibraryEntry entry)
    {
        var flyout = new MenuFlyout();
        var settings = new MenuItem
        {
            Header = Localizer.Translate("ui.per_game_settings"),
        };
        ToolTip.SetTip(settings, Localizer.Translate("ui.tip.per_game_settings"));
        settings.Click += (_, _) => AsyncEvent.Run(
            () => ShowGameSettingsForEntryAsync(entry),
            "editing per-game settings");
        flyout.Items.Add(settings);

        var details = new MenuItem
        {
            Header = Localizer.Translate("ui.game_details") + "...",
        };
        ToolTip.SetTip(details, Localizer.Translate("ui.tip.library_game_details"));
        details.Click += (_, _) => AsyncEvent.Run(
            () => ShowLibraryDetailsForEntryAsync(entry),
            "showing game details");
        flyout.Items.Add(details);
        return flyout;
    }

    private LibraryItem? FindLibraryItemByPath(string path)
    {
        return _allGames.FirstOrDefault(item =>
            string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
    }

    private async Task ShowLibraryDetailsForEntryAsync(GameLibraryEntry entry)
    {
        LibraryItem? item = FindLibraryItemByPath(entry.Path);
        if (item is null)
        {
            StatusText.Text = "Select a game first.";
            return;
        }

        await ShowLibraryDetailsForAsync(item).ConfigureAwait(true);
    }

    private async Task ShowGameSettingsForEntryAsync(GameLibraryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.GameId))
        {
            ShowError(
                "Per-Game Settings",
                "This game has no 3DO game ID yet; boot it once so the library can identify it.");
            return;
        }

        var window = new GameSettingsWindow(_settings, entry.GameId, entry.Name);
        if (await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            StatusText.Text = $"Per-game settings saved for {entry.Name}. Restart the disc to apply them.";
            ShowOsd("Per-game settings saved.", OsdSeverity.Success);
        }
    }

    private void OnContinueGame(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ContinueEntry entry })
        {
            return;
        }

        if (!File.Exists(entry.Entry.Path))
        {
            StatusText.Text = $"{entry.Entry.Name}: the disc image is missing.";
            ShowOsd(StatusText.Text, OsdSeverity.Warning);
            return;
        }

        // Boot the disc first, then load the exact state the shelf advertised. Booting
        // with the manual-slot auto-load disabled keeps one state from being replaced by
        // another between the check and the load.
        if (!OpenDiscPath(entry.Entry.Path, autoStart: true, loadManualSlot: false))
        {
            return;
        }

        if (entry.IsAutoSave)
        {
            AutoSaveManager? source = null;
            string? autoDirectory = Path.GetDirectoryName(entry.StatePath);
            if (!string.IsNullOrWhiteSpace(autoDirectory)
                && !PathsEqual(autoDirectory, _saveState.AutoSave.Directory))
            {
                string legacyRoot = Path.GetFullPath(_settings.SaveDirectory);
                if (PathsEqual(autoDirectory, Path.Combine(legacyRoot, "autosave")))
                {
                    source = new AutoSaveManager(legacyRoot);
                }
            }

            TryResumeAutoSave(announce: true, source: source);
        }
        else
        {
            SaveStateSlotManager? source = null;
            string? stateDirectory = Path.GetDirectoryName(entry.StatePath);
            if (!string.IsNullOrWhiteSpace(stateDirectory)
                && !PathsEqual(stateDirectory, _saveState.Slots.Directory))
            {
                source = new SaveStateSlotManager(stateDirectory, _settings.SaveSlotCount);
            }

            LoadSaveSlot(entry.Slot, source);
        }

        RefreshContinueShelf();
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string CountLabel(int count)
    {
        return count == 1 ? "1 game" : $"{count} games";
    }

    private async Task RefreshLibraryAsync()
    {
        if (Program.SmokeTest)
        {
            return;
        }

        var generation = ++_scanGeneration;
        _libraryScanCts?.Cancel();
        _libraryScanCts?.Dispose();
        var scanCts = new CancellationTokenSource();
        _libraryScanCts = scanCts;
        var folders = _settings.LibraryFolders.Count > 0
            ? _settings.LibraryFolders.ToList()
            : RecentFolders();
        var coverDirectory = _settings.CoverDirectory;
        var deduplicate = !_settings.ShowDuplicateLibraryEntries;
        var metadataPath = _settings.ResolveLibraryMetadataPath();
        _libraryImageCount = 0;
        StatusText.Text = folders.Count == 0
            ? "No game folders configured. Use File > Add Game Folder or Settings > Paths > Game folders."
            : "Scanning game folders...";

        var scanToken = scanCts.Token;
        if (_allGames.Count == 0 && folders.Count > 0)
        {
            // Paint the last known library before walking folders. Network libraries and
            // large collections can take several seconds just to enumerate; the cached
            // first page keeps the window responsive while the authoritative scan runs.
            var cacheStopwatch = Stopwatch.StartNew();
            try
            {
                IReadOnlyList<GameLibraryEntry> cachedEntries = await Task.Run(
                    () => GameLibraryScanner.LoadCachedEntries(
                        folders,
                        GameLibraryScanner.DefaultCachePath,
                        coverDirectory,
                        deduplicate),
                    scanToken).ConfigureAwait(true);
                if (!_shuttingDown && generation == _scanGeneration && cachedEntries.Count > 0)
                {
                    _libraryImageCount = cachedEntries.Count;
                    ReplaceLibraryEntries(cachedEntries);
                    _logger.ForCategory(LogCategory.Storage).Information(
                        "Library cache shown: {Count} entries, {Page} rendered in {ElapsedMs} ms.",
                        cachedEntries.Count,
                        _visibleGames.Count,
                        cacheStopwatch.ElapsedMilliseconds);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    exception,
                    "Library cache could not be shown before the scan.");
            }
        }

        var stopwatch = Stopwatch.StartNew();
        IReadOnlyList<GameLibraryEntry> finalEntries;
        try
        {
            (LibraryMetadataCatalog Metadata, DiscHealthCache Health, GameLibraryScanResult Scan) scanData =
                await Task.Run(
                    () =>
                    {
                        LibraryMetadataCatalog metadata = LibraryMetadataCatalog.Load(metadataPath);
                        DiscHealthCache health = DiscHealthCacheStore.Load();
                        GameLibraryScanResult scan = folders.Count == 0
                            ? new GameLibraryScanResult([], [])
                            : GameLibraryScanner.BeginScan(
                                folders,
                                cachePath: GameLibraryScanner.DefaultCachePath,
                                cancellationToken: scanToken,
                                coverDirectory: coverDirectory,
                                deduplicate: deduplicate);
                        return (metadata, health, scan);
                    },
                    scanToken).ConfigureAwait(true);
            if (_shuttingDown || generation != _scanGeneration)
            {
                return;
            }

            _libraryMetadata = scanData.Metadata;
            _discHealth = scanData.Health;
            GameLibraryScanResult initial = scanData.Scan;
            _libraryImageCount = initial.ImageCount;
            ReplaceLibraryEntries(initial.Entries);
            finalEntries = initial.Entries;
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library listed: {Count} entries from {Images} images in {ElapsedMs} ms ({Pending} pending metadata).",
                initial.Entries.Count,
                initial.ImageCount,
                stopwatch.ElapsedMilliseconds,
                initial.PendingPaths.Count);
            if (initial.PendingPaths.Count > 0)
            {
                var pendingCount = initial.PendingPaths.Count;
                var metadataProgress = new Progress<int>(count =>
                {
                    if (!_shuttingDown && generation == _scanGeneration && _libraryScanCts is not null)
                    {
                        StatusText.Text = $"Scanning metadata... {count} of {pendingCount} games";
                    }
                });
                IReadOnlyList<GameLibraryEntry> enriched = await Task.Run(
                    () => GameLibraryScanner.InspectPending(
                        initial.PendingPaths,
                        cachePath: GameLibraryScanner.DefaultCachePath,
                        progress: metadataProgress,
                        coverDirectory: coverDirectory,
                        cancellationToken: scanToken,
                        deduplicate: deduplicate),
                    scanToken).ConfigureAwait(true);
                if (_shuttingDown || generation != _scanGeneration)
                {
                    return;
                }

                var combined = initial.Entries
                    .Where(entry => !entry.Pending)
                    .Concat(enriched)
                    .ToList();
                finalEntries = deduplicate
                    ? GameLibraryScanner.Deduplicate(combined)
                    : combined;
                ReplaceLibraryEntries(finalEntries);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            StatusText.Text = $"Library scan failed: {exception.Message}";
            _logger.ForCategory(LogCategory.Storage).Error(exception, "Library scan failed.");
            return;
        }
        finally
        {
            if (ReferenceEquals(_libraryScanCts, scanCts))
            {
                _libraryScanCts = null;
            }

            scanCts.Dispose();
        }

        stopwatch.Stop();
        _logger.ForCategory(LogCategory.Storage).Information(
            "Library metadata completed: {Count} entries in {ElapsedMs} ms.",
            finalEntries.Count,
            stopwatch.ElapsedMilliseconds);

        if (finalEntries.Count > 0 && !_shuttingDown && generation == _scanGeneration)
        {
            _ = ApplyCoverResolutionsAsync(finalEntries, generation);
        }

        StatusText.Text = finalEntries.Count == 0
            ? "No discs found. Add a game folder from the File menu."
            : _libraryImageCount > finalEntries.Count
                ? $"{CountLabel(finalEntries.Count)} in the library "
                  + $"({_libraryImageCount:N0} images; {_libraryImageCount - finalEntries.Count:N0} duplicate copies hidden)."
                : $"{CountLabel(finalEntries.Count)} in the library.";
    }

    private async Task ApplyCoverResolutionsAsync(
        IReadOnlyList<GameLibraryEntry> entries,
        int generation)
    {
        _coverService.ReloadLocalCovers();
        _coverCts?.Cancel();
        _coverCts?.Dispose();
        var cts = new CancellationTokenSource();
        _coverCts = cts;
        IReadOnlyList<CoverResolution> resolutions;
        try
        {
            resolutions = await Task.Run(
                    () => _coverService.ResolveAllAsync(entries, cts.Token),
                    cts.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(
                exception,
                "Cover resolution failed; local covers remain available.");
            return;
        }
        catch (Exception exception)
        {
            _logger.ForCategory(LogCategory.Storage).Error(
                exception,
                "Cover resolution failed unexpectedly.");
            return;
        }

        if (_shuttingDown || generation != _scanGeneration)
        {
            return;
        }

        var byPath = new Dictionary<string, CoverResolution>(StringComparer.OrdinalIgnoreCase);
        foreach (CoverResolution resolution in resolutions)
        {
            byPath[resolution.EntryPath] = resolution;
        }

        var decorated = new List<GameLibraryEntry>(entries.Count);
        foreach (GameLibraryEntry entry in entries)
        {
            if (!byPath.TryGetValue(entry.Path, out CoverResolution? resolution)
                || !resolution.HasCover)
            {
                decorated.Add(entry with
                {
                    CoverSource = resolution?.CoverSource ?? "none",
                    CoverConfidence = resolution?.Score ?? 0.0,
                    CoverMatchName = resolution?.MatchedName ?? string.Empty,
                });
                continue;
            }

            if (resolution.NeedsDownload)
            {
                decorated.Add(entry with
                {
                    CoverSource = resolution.CoverSource,
                    CoverConfidence = resolution.Score,
                    CoverMatchName = resolution.MatchedName,
                });
            }
            else
            {
                decorated.Add(entry with
                {
                    CoverPath = resolution.CoverPath!,
                    CoverSource = resolution.CoverSource,
                    CoverConfidence = resolution.Score,
                    CoverMatchName = resolution.MatchedName,
                });
            }
        }

        var updated = 0;
        if (_allGames.Count == decorated.Count)
        {
            var itemsByPath = new Dictionary<string, LibraryItem>(
                _allGames.Count,
                StringComparer.OrdinalIgnoreCase);
            foreach (LibraryItem item in _allGames)
            {
                itemsByPath[item.Path] = item;
            }

            foreach (GameLibraryEntry entry in decorated)
            {
                if (itemsByPath.TryGetValue(entry.Path, out LibraryItem? item))
                {
                    // Cover resolution works on raw scanner entries, so the user state,
                    // metadata, and disc health must be reapplied before the item updates.
                    // Without this, a cover refresh would drop favorites, play time,
                    // collections, and completion badges from the visible cards.
                    item.Update(DecorateEntry(entry));
                    updated++;
                }
            }
        }

        if (updated == decorated.Count)
        {
            _logger.ForCategory(LogCategory.Storage).Information(
                "Library cover decorations updated in place: {Count} items.",
                updated);
        }
        else
        {
            ReplaceLibraryEntries(decorated);
        }

        var autoDownload = _settings.AutoDownloadCovers && !_suppressAutoDownloadOnce;
        _suppressAutoDownloadOnce = false;
        if (autoDownload)
        {
            List<CoverResolution> pending = resolutions
                .Where(resolution => resolution.NeedsDownload)
                .ToList();
            if (pending.Count > 0)
            {
                _ = DownloadCoversAsync(pending, generation, cts.Token);
            }
        }
    }

    private async Task DownloadCoversAsync(
        IReadOnlyList<CoverResolution> resolutions,
        int generation,
        CancellationToken cancellationToken)
    {
        try
        {
            var progress = new Progress<CoverDownloadProgress>(value =>
            {
                if (!_shuttingDown && generation == _scanGeneration)
                {
                    StatusText.Text = $"Downloading cover art... {value.Completed}/{value.Total}";
                }
            });
            CoverDownloadResult result = await _coverService
                .DownloadMissingAsync(resolutions, progress, cancellationToken)
                .ConfigureAwait(true);
            if (_shuttingDown || generation != _scanGeneration)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in result.CoverPaths)
            {
                LibraryItem? item = _allGames.FirstOrDefault(candidate =>
                    string.Equals(candidate.Path, pair.Key, StringComparison.OrdinalIgnoreCase));
                item?.SetCoverPath(pair.Value);
            }

            foreach (CoverDownloadFailure failure in result.Failures)
            {
                _logger.ForCategory(LogCategory.Storage).Debug(
                    "Cover download failed for {CoverId}: {Message}",
                    failure.CoverId,
                    failure.Message);
            }

            StatusText.Text = result.Failed == 0
                ? $"Cover art: {result.Downloaded} downloaded, {result.Skipped} cached."
                : $"Cover art: {result.Downloaded} downloaded, {result.Failed} failed (see log).";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Storage).Debug(exception, "Cover download failed.");
        }
        catch (Exception exception)
        {
            _logger.ForCategory(LogCategory.Storage).Error(exception, "Cover download failed unexpectedly.");
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRefreshCoverCatalogAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(RefreshCoverCatalogAsync, "refreshing the cover catalog");
    }

    private async Task RefreshCoverCatalogAsync()
    {
        CoverCatalogRefreshResult result = await _coverService
            .RefreshCatalogAsync(force: true)
            .ConfigureAwait(true);
        if (_shuttingDown)
        {
            return;
        }

        StatusText.Text = result.Success
            ? $"Cover catalog {result.PackVersion}: {result.CoverCount} covers."
            : $"Cover catalog unavailable: {result.Error}";
        if (result.Success)
        {
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnDownloadMissingCoversAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(DownloadMissingCoversAsync, "downloading missing cover art");
    }

    private async Task DownloadMissingCoversAsync()
    {
        if (_allGames.Count == 0)
        {
            StatusText.Text = "Scan a library before downloading covers.";
            return;
        }

        var entries = _allGames.Select(item => item.Entry).ToList();
        IReadOnlyList<CoverResolution> resolutions;
        try
        {
            resolutions = await Task.Run(() => _coverService.ResolveAllAsync(entries))
                .ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Host).Debug(exception, "Cover resolution failed.");
            StatusText.Text = $"Cover resolution failed: {exception.Message}";
            return;
        }

        List<CoverResolution> pending = resolutions
            .Where(resolution => resolution.NeedsDownload)
            .ToList();
        if (pending.Count == 0)
        {
            StatusText.Text = "All resolved covers are already cached.";
            return;
        }

        await DownloadCoversAsync(pending, _scanGeneration, CancellationToken.None)
            .ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnDownloadAllCoversAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(DownloadAllCoversAsync, "downloading all cover art");
    }

    private async Task DownloadAllCoversAsync()
    {
        try
        {
            var progress = new Progress<CoverDownloadProgress>(value =>
            {
                if (!_shuttingDown)
                {
                    StatusText.Text = value.Total == 0
                        ? $"Downloading cover pack... {value.Bytes:N0} bytes"
                        : $"Downloading cover art... {value.Completed}/{value.Total}";
                }
            });
            CoverDownloadResult result = await _coverService
                .DownloadAllAsync(progress)
                .ConfigureAwait(true);
            if (_shuttingDown)
            {
                return;
            }

            if (_coverService.Index is null)
            {
                StatusText.Text = "Cover catalog unavailable; no covers were downloaded.";
                return;
            }

            StatusText.Text = result.Failed == 0
                ? $"Cover art: {result.Downloaded} downloaded, {result.Skipped} cached."
                : $"Cover art: {result.Downloaded} downloaded, {result.Failed} failed (see log).";
            await RefreshLibraryAsync().ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException
            or ObjectDisposedException)
        {
            _logger.ForCategory(LogCategory.Host).Debug(exception, "Cover download failed.");
            StatusText.Text = $"Cover download failed: {exception.Message}";
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnClearCoverCacheAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (!_coverCacheClearPending)
        {
            _coverCacheClearPending = true;
            StatusText.Text = "Click Clear Cover Cache again to delete the online catalog and downloaded covers.";
            return;
        }

        _coverCacheClearPending = false;
        _coverService.ClearCache();
        _suppressAutoDownloadOnce = true;
        StatusText.Text = "Online cover cache cleared.";
        AsyncEvent.Run(RefreshLibraryAsync, "refreshing game covers");
    }

    private void ReplaceLibraryEntries(IReadOnlyList<GameLibraryEntry> entries)
    {
        var stopwatch = Stopwatch.StartNew();
        var selectedPath = SelectedLibraryItem()?.Path;
        ClearLibraryItems();
        foreach (var entry in entries
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            _allGames.Add(new LibraryItem(DecorateEntry(entry)));
        }

        long createdMs = stopwatch.ElapsedMilliseconds;
        ApplyLibraryFilter();
        RefreshContinueShelf();
        _logger.ForCategory(LogCategory.Storage).Information(
            "Library UI replace: {Count} items created in {CreatedMs} ms, first page applied in {TotalMs} ms.",
            _allGames.Count,
            createdMs,
            stopwatch.ElapsedMilliseconds);
        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            return;
        }

        var reselect = _allGames.FirstOrDefault(item =>
            string.Equals(item.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
        if (reselect is null)
        {
            return;
        }

        if (_visibleGames.Contains(reselect))
        {
            SelectLibraryItem(reselect);
        }
        else
        {
            _libraryController.DeferSelection(reselect);
        }
    }

    private void ClearLibraryItems()
    {
        _libraryController.Clear();
        _libraryController.BeginSelectionSync();
        GridLibraryList.SelectedItem = null;
        ListLibraryList.SelectedItem = null;
        CoverlessListLibraryList.SelectedItem = null;
        _libraryController.EndSelectionSync();
        _visibleGames.Clear();
        LibraryDetailsButton.IsEnabled = false;
        foreach (var item in _allGames)
        {
            item.Dispose();
        }

        _allGames.Clear();
        CoverCache.Clear();
    }

    private List<string> RecentFolders()
    {
        var folders = new List<string>();
        foreach (var disc in _settings.RecentDiscs)
        {
            var folder = Path.GetDirectoryName(disc);
            if (folder is not null && !folders.Exists(existing =>
                    string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase)))
            {
                folders.Add(folder);
            }
        }

        return folders;
    }

    private void UpdateRecentMenu()
    {
        RecentMenu.Items.Clear();
        if (_settings.RecentDiscs.Count == 0)
        {
            var empty = new MenuItem { Header = "No recent discs", IsEnabled = false };
            ToolTip.SetTip(empty, "No discs have been opened recently.");
            RecentMenu.Items.Add(empty);
            return;
        }

        foreach (var path in _settings.RecentDiscs.Take(10))
        {
            var item = new MenuItem { Header = Path.GetFileName(path) };
            ToolTip.SetTip(item, path);
            item.Click += (_, _) => OpenDiscPath(path, autoStart: true, loadManualSlot: true);
            RecentMenu.Items.Add(item);
        }

        RecentMenu.Items.Add(new Separator());
        var clear = new MenuItem { Header = "Clear Recent" };
        ToolTip.SetTip(clear, "Clear the recent-discs list.");
        clear.Click += (_, _) =>
        {
            _settings.RecentDiscs.Clear();
            SettingsPersistence.Save(_settings);
            UpdateRecentMenu();
        };
        RecentMenu.Items.Add(clear);
    }
}
