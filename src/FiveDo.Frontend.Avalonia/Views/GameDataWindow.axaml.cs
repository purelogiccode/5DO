using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Shows per-game data usage and offers scoped deletion plus a dry-run-first orphan
/// cleanup.
/// </summary>
public partial class GameDataWindow : Window
{
    private readonly GameDataService _service;
    private readonly GameDataGame _game;
    private readonly GameDataGame[] _libraryGames;
    private GameDataUsage _usage;
    private GameDataOrphanScan? _orphans;
    private GameDataCategory? _pendingCategory;
    private bool _pendingOrphans;
    private bool _changed;

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public GameDataWindow()
    {
        InitializeComponent();
        string previewRoot = Path.Combine(Path.GetTempPath(), "5do-game-data-preview");
        _service = new GameDataService(new GameDataOptions
        {
            Settings = new AppSettings
            {
                SaveDirectory = Path.Combine(previewRoot, "states"),
                ScreenshotDirectory = Path.Combine(previewRoot, "screenshots"),
            },
            SaveDirectory = Path.Combine(previewRoot, "states"),
            ScreenshotDirectory = Path.Combine(previewRoot, "screenshots"),
            CheatsDirectory = Path.Combine(previewRoot, "cheats"),
            CoverDirectory = Path.Combine(previewRoot, "covers"),
            CoverCacheDirectory = Path.Combine(previewRoot, "cover-cache"),
            MetadataPath = Path.Combine(previewRoot, "library-metadata.json"),
            LibraryStatePath = Path.Combine(previewRoot, "library-state.json"),
        });
        _game = new GameDataGame(string.Empty, "No game", string.Empty);
        _libraryGames = [];
        _usage = _service.Inspect(_game);
        RefreshUsage("No game data is available.");
    }

    /// <summary>Creates the manager for one game.</summary>
    /// <param name="service">Data service over the configured folders.</param>
    /// <param name="game">Game to inspect.</param>
    /// <param name="libraryGames">Every library game used by orphan matching.</param>
    public GameDataWindow(
        GameDataService service,
        GameDataGame game,
        IEnumerable<GameDataGame>? libraryGames = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(game);
        InitializeComponent();
        _service = service;
        _game = game;
        _libraryGames = libraryGames?.ToArray() ?? [];
        _usage = service.Inspect(game);
        RefreshUsage("Choose a category to inspect. Deletion is scoped to this game and asks for confirmation.");
    }

    /// <summary>Consumes the changed flag after the dialog closes.</summary>
    /// <returns><see langword="true"/> when at least one item was removed.</returns>
    public bool ConsumeChanged()
    {
        bool changed = _changed;
        _changed = false;
        return changed;
    }

    private void RefreshUsage(string status)
    {
        _usage = _service.Inspect(_game);
        CategoryList.ItemsSource = _usage.Categories;
        HeaderText.Text = string.IsNullOrWhiteSpace(_game.GameName) ? "Game Data" : _game.GameName;
        SubheaderText.Text = string.IsNullOrWhiteSpace(_game.DiscPath)
            ? $"{_game.GameId} - {_usage.TotalSizeText}"
            : $"{_game.GameId} - {_usage.TotalSizeText} - {_game.DiscPath}";
        StatusText.Text = status;
        _pendingCategory = null;
    }

    private void OnOpenCategory(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameDataCategory category })
        {
            return;
        }

        GameDataCategoryUsage usage = _usage.Get(category);
        if (usage.Items.Count == 0)
        {
            StatusText.Text = $"{usage.DisplayName} has no files for this game.";
            return;
        }

        string? directory = Path.GetDirectoryName(usage.PathText);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            StatusText.Text = "The folder for this category could not be found.";
            return;
        }

        OpenPath(directory);
    }

    private void OnDeleteCategory(object? sender, RoutedEventArgs e)
    {
        _pendingOrphans = false;
        if (sender is not Button { Tag: GameDataCategory category })
        {
            return;
        }

        GameDataCategoryUsage usage = _usage.Get(category);
        if (!usage.CanDelete)
        {
            StatusText.Text = $"{usage.DisplayName} cannot be deleted for this game.";
            return;
        }

        if (_pendingCategory != category)
        {
            _pendingCategory = category;
            var warning = category == GameDataCategory.Metadata
                ? " This also clears the game's favorites, play time, completion, and note record."
                : string.Empty;
            StatusText.Text =
                $"Click Delete again to permanently remove {usage.FileCount} item(s) "
                + $"({GameDataUsage.FormatBytes(usage.TotalBytes)}) from {usage.DisplayName}."
                + warning;
            return;
        }

        _pendingCategory = null;
        GameDataDeleteResult result = _service.DeleteCategory(_game, category);
        if (_service.ConsumeSettingsChanged())
        {
            SettingsPersistence.Save(_service.Settings);
        }

        if (result.Deleted > 0)
        {
            _changed = true;
        }

        string message = result.Deleted == 0
            ? $"Nothing was deleted from {usage.DisplayName}."
            : $"Deleted {result.Deleted} item(s) from {usage.DisplayName}, "
              + $"freeing {GameDataUsage.FormatBytes(result.BytesFreed)}.";
        if (result.Refused.Count > 0)
        {
            message += $" {result.Refused.Count} item(s) were refused because they are outside the managed folders.";
        }

        if (result.Errors.Count > 0)
        {
            message += $" {result.Errors.Count} item(s) could not be removed.";
        }

        RefreshUsage(message);
    }

    private void OnScanOrphans(object? sender, RoutedEventArgs e)
    {
        _pendingOrphans = false;
        if (_libraryGames.Length == 0)
        {
            _orphans = null;
            OrphanList.ItemsSource = null;
            DeleteOrphansButton.IsEnabled = false;
            OrphanStatusText.Text = "No library games are loaded; the orphan scan is disabled.";
            StatusText.Text = "Add a game folder before scanning for orphans.";
            return;
        }

        _orphans = _service.ScanOrphans(_libraryGames);
        ApplyOrphanScan(_orphans);
        StatusText.Text = _orphans.HasItems
            ? $"Dry run: {_orphans.Count} orphaned item(s), {_orphans.TotalSizeText}. Nothing has been deleted."
            : "No orphaned data was found.";
    }

    private void OnDeleteOrphans(object? sender, RoutedEventArgs e)
    {
        _pendingCategory = null;
        if (_orphans is null || !_orphans.HasItems)
        {
            return;
        }

        if (!_pendingOrphans)
        {
            _pendingOrphans = true;
            StatusText.Text =
                $"Click Delete Orphans again to permanently remove {_orphans.Count} item(s) "
                + $"({_orphans.TotalSizeText}).";
            return;
        }

        _pendingOrphans = false;
        GameDataDeleteResult result = _service.CleanOrphans(_orphans);
        if (_service.ConsumeSettingsChanged())
        {
            SettingsPersistence.Save(_service.Settings);
        }

        if (result.Deleted > 0)
        {
            _changed = true;
        }

        string message = result.Deleted == 0
            ? "No orphaned items were deleted."
            : $"Deleted {result.Deleted} orphaned item(s), freeing {GameDataUsage.FormatBytes(result.BytesFreed)}.";
        if (result.Errors.Count > 0)
        {
            message += $" {result.Errors.Count} item(s) could not be removed.";
        }

        _orphans = _service.ScanOrphans(_libraryGames);
        ApplyOrphanScan(_orphans);
        if (_orphans.HasItems)
        {
            message += $" {_orphans.Count} item(s) remain.";
        }

        StatusText.Text = message;
    }

    private void ApplyOrphanScan(GameDataOrphanScan scan)
    {
        OrphanList.ItemsSource = scan.Items;
        DeleteOrphansButton.IsEnabled = scan.Items.Any(item => item.CanDelete);
        OrphanStatusText.Text = scan.HasItems
            ? $"Dry run: {scan.Count} item(s), {scan.TotalSizeText}."
            : "No orphaned data was found.";
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OpenPath(string path)
    {
        try
        {
            Process? process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
            });
            if (process is null)
            {
                StatusText.Text = $"Could not open {path}.";
                return;
            }

            process.Dispose();
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or Win32Exception
            or FileNotFoundException
            or DirectoryNotFoundException)
        {
            StatusText.Text = $"Could not open {path}: {exception.Message}";
        }
    }
}
