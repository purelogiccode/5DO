using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Shows the offline metadata, activity, compatibility, save slots, and media for one
/// library game, with actions to boot it or edit its metadata.
/// </summary>
public partial class GameDetailsWindow : Window
{
    private readonly LibraryItem _item;
    private readonly LibraryState _libraryState;
    private readonly IReadOnlyList<GameLibraryEntry> _libraryEntries;
    private readonly RetroAchievementsSettings _achievementSettings;
    private readonly string _metadataPath;
    private readonly string _saveDirectory;
    private readonly string _screenshotDirectory;
    private readonly int _slotCount;
    private readonly AppSettings? _settings;
    private GameDetailsInfo _details;
    private MultiDiscSet? _discSet;
    private Bitmap? _cover;
    private bool _organizationChanged;
    private bool _suppressCompletionChange;
    private string? _playPath;
    private IReadOnlyList<string>? _playlistPaths;

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public GameDetailsWindow()
    {
        InitializeComponent();
        _item = new LibraryItem(new GameLibraryEntry(
            string.Empty,
            "ISO",
            0,
            string.Empty,
            "No game",
            Known: false,
            Error: string.Empty));
        _libraryState = new LibraryState();
        _libraryEntries = [];
        _achievementSettings = new RetroAchievementsSettings();
        _metadataPath = LibraryMetadataStore.DefaultPath;
        _saveDirectory = string.Empty;
        _screenshotDirectory = string.Empty;
        _slotCount = 10;
        _details = new GameDetailsInfo(_item.Entry, [], [], 0, null, 0);
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
        UpdateAchievementStatus();
        UpdateGameSettingsStatus();
        StatusText.Text = "Select a game to show its details.";
    }

    /// <summary>Creates the details window for one library item.</summary>
    /// <param name="item">Library item to describe.</param>
    /// <param name="libraryState">Library organization state.</param>
    /// <param name="metadataPath">Offline library metadata file.</param>
    /// <param name="saveDirectory">Save-slot directory.</param>
    /// <param name="screenshotDirectory">Screenshot directory.</param>
    /// <param name="slotCount">Number of save slots to inspect.</param>
    /// <param name="libraryEntries">Optional full library for multi-disc detection.</param>
    /// <param name="achievementSettings">RetroAchievements account settings.</param>
    /// <param name="settings">Optional full settings used for data management.</param>
    public GameDetailsWindow(
        LibraryItem item,
        LibraryState libraryState,
        string metadataPath,
        string saveDirectory,
        string screenshotDirectory,
        int slotCount = 10,
        IEnumerable<GameLibraryEntry>? libraryEntries = null,
        RetroAchievementsSettings? achievementSettings = null,
        AppSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(libraryState);
        ArgumentNullException.ThrowIfNull(metadataPath);
        _item = item;
        _libraryState = libraryState;
        _libraryEntries = libraryEntries?.ToArray() ?? [];
        _achievementSettings = achievementSettings ?? new RetroAchievementsSettings();
        _settings = settings;
        _metadataPath = metadataPath;
        _saveDirectory = saveDirectory;
        _screenshotDirectory = screenshotDirectory;
        _slotCount = Math.Clamp(slotCount, 1, 100);
        InitializeComponent();
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
        UpdateAchievementStatus();
        UpdateGameSettingsStatus();
        LoadCover();
    }

    private void UpdateGameSettingsStatus()
    {
        if (_settings is null || string.IsNullOrWhiteSpace(_details.Entry.GameId))
        {
            GameSettingsStatusText.Text = "None (using global values)";
            return;
        }

        string[] overridden = GameSettingsOverrides
            .Show(_settings, _details.Entry.GameId)
            .Where(state => !string.IsNullOrWhiteSpace(state.OverrideValue))
            .Select(state => state.Label)
            .ToArray();
        GameSettingsStatusText.Text = overridden.Length == 0
            ? "None (using global values)"
            : string.Join(", ", overridden);
    }

    private bool _metadataChanged;

    /// <summary>Consumes the metadata-changed flag after the dialog closes.</summary>
    /// <returns><see langword="true"/> when the user saved metadata from this window.</returns>
    public bool ConsumeMetadataChanged()
    {
        bool changed = _metadataChanged;
        _metadataChanged = false;
        return changed;
    }

    /// <summary>Consumes the organization-changed flag after the dialog closes.</summary>
    /// <returns><see langword="true"/> when collections or the hidden state changed.</returns>
    public bool ConsumeOrganizationChanged()
    {
        bool changed = _organizationChanged;
        _organizationChanged = false;
        return changed;
    }

    /// <summary>Consumes the playback request after the dialog closes.</summary>
    /// <returns>The selected disc path and optional full-set playlist.</returns>
    public (string? Path, IReadOnlyList<string>? Playlist) ConsumePlayback()
    {
        var playback = (_playPath, _playlistPaths);
        _playPath = null;
        _playlistPaths = null;
        return playback;
    }

    private GameDetailsInfo BuildDetails()
    {
        LibraryMetadataCatalog catalog = LibraryMetadataCatalog.Load(_metadataPath);
        GameLibraryEntry organized = _libraryState.Apply(_item.Entry);
        LibraryMetadataRecord? record = catalog.Find(organized.GameId, organized.Path);
        GameLibraryEntry entry = string.IsNullOrWhiteSpace(organized.GameId)
            && string.IsNullOrWhiteSpace(organized.Path)
                ? organized
                : catalog.Apply(organized);
        if (_settings is not null)
        {
            entry = LibraryPatches.Apply(entry, _settings);
        }
        IReadOnlyList<SaveStateSlotInfo> slots = [];
        if (!string.IsNullOrWhiteSpace(_saveDirectory))
        {
            try
            {
                SaveStateLayout.MigrateLegacyLayout(_saveDirectory);
                slots = string.IsNullOrWhiteSpace(entry.GameId)
                    ? SaveStateLayout.ListAllSlots(_saveDirectory, _slotCount)
                    : SaveStateSlotManager.ForGame(_saveDirectory, entry.GameId, _slotCount).List();
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                Serilog.Log.Debug(exception, "Game details could not list save slots.");
            }
        }

        var screenshots = 0;
        if (!string.IsNullOrWhiteSpace(_screenshotDirectory))
        {
            try
            {
                screenshots = ScreenshotLibrary.List(_screenshotDirectory, entry.Name).Count;
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException)
            {
                Serilog.Log.Debug(exception, "Game details could not list screenshots.");
            }
        }

        CompatibilityInfo? compatibility = CompatibilityCatalog.Default.Find(entry.Name, entry.Path);
        _discSet = MultiDiscCatalog.FindSet(entry, _libraryEntries);
        return GameDetailsInfo.Create(entry, record, slots, screenshots, compatibility);
    }

    private void LoadCover()
    {
        _cover?.Dispose();
        _cover = null;
        CoverImage.Source = null;
        var path = _details.Entry.CoverPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            _cover = Bitmap.DecodeToHeight(stream, 360);
            CoverImage.Source = _cover;
        }
        catch (Exception exception) when (exception is IOException
            or ArgumentException
            or UnauthorizedAccessException
            or NotSupportedException
            or InvalidOperationException)
        {
            Serilog.Log.Debug(exception, "Game details could not decode the cover for {Path}.", path);
        }
    }

    private void OnPlay(object? sender, RoutedEventArgs e)
    {
        _playPath = _details.Entry.Path;
        Close(true);
    }

    private void OnPlaySelectedDisc(object? sender, RoutedEventArgs e)
    {
        int index = DiscSetCombo.SelectedIndex;
        _playPath = _discSet is not null && index >= 0 && index < _discSet.Discs.Count
            ? _discSet.Discs[index].Entry.Path
            : _details.Entry.Path;
        _playlistPaths = null;
        Close(true);
    }

    private void OnPlaySet(object? sender, RoutedEventArgs e)
    {
        if (_discSet is null)
        {
            _playPath = _details.Entry.Path;
            _playlistPaths = null;
            Close(true);
            return;
        }

        int index = Math.Clamp(DiscSetCombo.SelectedIndex, 0, _discSet.Discs.Count - 1);
        _playPath = _discSet.Discs[index].Entry.Path;
        _playlistPaths = _discSet.Discs.Select(disc => disc.Entry.Path).ToArray();
        Close(true);
    }

    private void UpdateDiscSet()
    {
        DiscSetPanel.IsVisible = _discSet is { Discs.Count: > 1 };
        if (_discSet is not { Discs.Count: > 1 })
        {
            DiscSetCombo.ItemsSource = null;
            return;
        }

        DiscSetCombo.ItemsSource = _discSet.Discs.Select(disc => disc.Label).ToArray();
        DiscSetCombo.SelectedIndex = Math.Clamp(
            _discSet.SelectedIndex,
            0,
            _discSet.Discs.Count - 1);
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(false);

    private void OnCompletionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressCompletionChange || string.IsNullOrWhiteSpace(_details.Entry.Path))
        {
            return;
        }

        LibraryCompletionStatus status = CompletionBox.SelectedIndex switch
        {
            1 => LibraryCompletionStatus.Playing,
            2 => LibraryCompletionStatus.Completed,
            3 => LibraryCompletionStatus.Abandoned,
            _ => LibraryCompletionStatus.Unset,
        };
        if (status == _details.Entry.CompletionStatus)
        {
            return;
        }

        _libraryState.SetCompletion(_details.Entry.GameId, _details.Entry.Path, status);
        _organizationChanged = true;
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        StatusText.Text = status == LibraryCompletionStatus.Unset
            ? "Completion status cleared."
            : $"Completion status: {_details.CompletionStatusText}.";
    }

    private void SyncCompletionBox()
    {
        _suppressCompletionChange = true;
        CompletionBox.SelectedIndex = _details.Entry.CompletionStatus switch
        {
            LibraryCompletionStatus.Playing => 1,
            LibraryCompletionStatus.Completed => 2,
            LibraryCompletionStatus.Abandoned => 3,
            _ => 0,
        };
        _suppressCompletionChange = false;
    }

    private void SyncNotesBox()
    {
        NotesBox.Text = _details.Entry.Notes;
    }

    private void OnSaveNotes(object? sender, RoutedEventArgs e)
    {
        SaveNotes(NotesBox.Text);
    }

    private void OnClearNotes(object? sender, RoutedEventArgs e)
    {
        NotesBox.Text = string.Empty;
        SaveNotes(string.Empty);
    }

    private void SaveNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(_details.Entry.Path))
        {
            StatusText.Text = "This game has no disc path.";
            return;
        }

        string stored = _libraryState.SetNotes(_details.Entry.GameId, _details.Entry.Path, notes);
        LibraryStateStore.Save(_libraryState);
        _organizationChanged = true;
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        StatusText.Text = stored.Length == 0 ? "Note cleared." : "Note saved.";
    }

    private void OnCollections(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(EditCollectionsAsync, "editing game collections");
    }

    private void OnScreenshots(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ShowScreenshotsAsync, "showing game screenshots");
    }

    private void OnManageData(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(ManageDataAsync, "managing game data");
    }

    private void OnGameSettings(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(EditGameSettingsAsync, "editing per-game settings");
    }

    private async Task EditGameSettingsAsync()
    {
        if (_settings is null)
        {
            StatusText.Text = "Settings are unavailable for this window.";
            return;
        }

        if (string.IsNullOrWhiteSpace(_details.Entry.GameId))
        {
            StatusText.Text = "This game has no 3DO game ID yet.";
            return;
        }

        var window = new GameSettingsWindow(_settings, _details.Entry.GameId, _details.Entry.Name);
        if (await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            UpdateGameSettingsStatus();
            StatusText.Text = "Per-game settings saved.";
        }
    }

    private async Task ManageDataAsync()
    {
        AppSettings settings = _settings ?? new AppSettings
        {
            SaveDirectory = _saveDirectory,
            ScreenshotDirectory = _screenshotDirectory,
            LibraryMetadataPath = _metadataPath,
            SaveSlotCount = _slotCount,
        };
        var service = new GameDataService(GameDataOptions.FromSettings(settings));
        var window = new GameDataWindow(
            service,
            GameDataGame.FromEntry(_details.Entry),
            _libraryEntries.Select(GameDataGame.FromEntry));
        await window.ShowDialog(this).ConfigureAwait(true);
        if (service.ConsumeSettingsChanged())
        {
            AppSettingsStore.Save(settings);
        }

        if (!window.ConsumeChanged())
        {
            return;
        }

        _libraryState.Games = LibraryStateStore.Load().Games;
        _metadataChanged = true;
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
        LoadCover();
        StatusText.Text = "Game data changed.";
    }

    private void OnLoadAchievements(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(LoadAchievementsAsync, "loading RetroAchievements progress");
    }

    private async Task LoadAchievementsAsync()
    {
        if (string.IsNullOrWhiteSpace(_details.Entry.Path))
        {
            AchievementStatusText.Text = "This game has no disc path.";
            return;
        }

        AchievementLoadButton.IsEnabled = false;
        AchievementStatusText.Text = "Loading RetroAchievements progress...";
        try
        {
            LibraryAchievementProgress progress = await RetroAchievementsLibraryProgress
                .LoadAsync(_details.Entry.Path, _achievementSettings)
                .ConfigureAwait(true);
            if (!progress.Success)
            {
                AchievementStatusText.Text = progress.Error;
                AchievementProgressText.Text = string.Empty;
                return;
            }

            AchievementStatusText.Text = progress.GameTitle;
            AchievementProgressText.Text =
                $"{progress.UnlockedAchievements}/{progress.TotalAchievements} achievements · "
                + $"{progress.UnlockedPoints}/{progress.TotalPoints} points";
        }
        finally
        {
            AchievementLoadButton.IsEnabled = true;
        }
    }

    private void UpdateAchievementStatus()
    {
        if (!_achievementSettings.Enabled)
        {
            AchievementStatusText.Text = "RetroAchievements is disabled in Configuration.";
            return;
        }

        AchievementStatusText.Text =
            string.IsNullOrWhiteSpace(_achievementSettings.Username)
            || string.IsNullOrWhiteSpace(_achievementSettings.ApiToken)
                ? "Sign in from Configuration > RetroAchievements first."
                : "Ready to load progress.";
    }

    private async Task ShowScreenshotsAsync()
    {
        if (string.IsNullOrWhiteSpace(_screenshotDirectory))
        {
            StatusText.Text = "The screenshot directory is not configured.";
            return;
        }

        var window = new ScreenshotGalleryWindow(_screenshotDirectory, _details.Entry.Name);
        await window.ShowDialog(this).ConfigureAwait(true);
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
    }

    private async Task EditCollectionsAsync()
    {
        var window = new GameCollectionsWindow(_libraryState, _details.Entry);
        GameCollectionsResult? result = await window.ShowDialog<GameCollectionsResult?>(this).ConfigureAwait(true);
        if (result is null)
        {
            return;
        }

        _libraryState.SetHidden(_details.Entry.GameId, _details.Entry.Path, result.Hidden);
        _libraryState.SetCollections(_details.Entry.GameId, _details.Entry.Path, result.Collections);
        _organizationChanged = true;
        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
    }

    private void OnEditMetadata(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(EditMetadataAsync, "editing game metadata");
    }

    private async Task EditMetadataAsync()
    {
        var window = new GameMetadataWindow(
            _details.Entry.GameId,
            _details.Entry.Path,
            _metadataPath,
            _details.Entry.Name,
            _libraryState);
        if (!await window.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            return;
        }

        _metadataChanged = true;
        if (window.ConsumeNotesChanged())
        {
            _organizationChanged = true;
        }

        _details = BuildDetails();
        DataContext = _details;
        SyncCompletionBox();
        SyncNotesBox();
        UpdateDiscSet();
        LoadCover();
        StatusText.Text = "Metadata saved.";
    }

    private void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        string? directory = Path.GetDirectoryName(_details.Entry.Path);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            StatusText.Text = "The disc folder could not be found.";
            return;
        }

        OpenPath(directory);
    }

    private void OnOpenMedia(object? sender, RoutedEventArgs e)
    {
        if (MediaList.SelectedItem is not string path)
        {
            StatusText.Text = "Select a media file first.";
            return;
        }

        OpenPath(path);
    }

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

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _cover?.Dispose();
        _cover = null;
        base.OnClosed(e);
    }
}
