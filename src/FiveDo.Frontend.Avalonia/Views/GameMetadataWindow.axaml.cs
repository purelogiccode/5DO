using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Edits the offline library metadata record for one disc.</summary>
public partial class GameMetadataWindow : Window
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
    private readonly string _gameId;
    private readonly string _discPath;
    private readonly string _metadataPath;
    private readonly string _fallbackTitle;
    private readonly LibraryState? _libraryState;
    private readonly string _originalNotes;
    private readonly List<string> _media = [];
    private bool _notesChanged;

    /// <summary>Creates an empty editor for XAML preview and smoke tests.</summary>
    public GameMetadataWindow()
        : this(string.Empty, string.Empty, LibraryMetadataStore.DefaultPath, string.Empty)
    {
    }

    /// <summary>Creates the metadata editor.</summary>
    /// <param name="gameId">4DO game ID, or empty.</param>
    /// <param name="discPath">Disc path, or empty.</param>
    /// <param name="metadataPath">Metadata JSON path.</param>
    /// <param name="fallbackTitle">Title to show when no record exists.</param>
    /// <param name="libraryState">Optional library state for editing the private note.</param>
    public GameMetadataWindow(
        string gameId,
        string discPath,
        string metadataPath,
        string fallbackTitle,
        LibraryState? libraryState = null)
    {
        ArgumentNullException.ThrowIfNull(metadataPath);
        InitializeComponent();
        _gameId = gameId;
        _discPath = discPath;
        _metadataPath = metadataPath;
        _fallbackTitle = fallbackTitle;
        _libraryState = libraryState;
        PathText.Text = metadataPath;
        LibraryMetadataRecord? record = LibraryMetadataCatalog.Load(metadataPath).Find(gameId, discPath);
        TitleBox.Text = record?.Title ?? fallbackTitle;
        DeveloperBox.Text = record?.Developer ?? string.Empty;
        PublisherBox.Text = record?.Publisher ?? string.Empty;
        YearBox.Text = record?.ReleaseYear ?? string.Empty;
        GenreBox.Text = record?.Genre ?? string.Empty;
        RegionsBox.Text = record?.Regions ?? string.Empty;
        PlayersBox.Text = (record?.Players ?? 0).ToString(CultureInfo.InvariantCulture);
        DescriptionBox.Text = record?.Description ?? string.Empty;
        _originalNotes = libraryState is not null && !string.IsNullOrWhiteSpace(discPath)
            ? libraryState.Find(gameId, discPath)?.Notes ?? string.Empty
            : string.Empty;
        NotesBox.Text = _originalNotes;
        NotesBox.IsEnabled = libraryState is not null && !string.IsNullOrWhiteSpace(discPath);
        _media.AddRange(record?.Media ?? []);
        MediaList.ItemsSource = _media;
        StatusText.Text = record is null
            ? "No metadata record; saving adds one."
            : "Editing an existing metadata record.";
        SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(gameId) || !string.IsNullOrWhiteSpace(discPath);
        ClearButton.IsEnabled = record is not null;
    }

    /// <summary>Consumes the note-changed flag after the dialog closes.</summary>
    /// <returns><see langword="true"/> when the private note was changed.</returns>
    public bool ConsumeNotesChanged()
    {
        bool changed = _notesChanged;
        _notesChanged = false;
        return changed;
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (!int.TryParse(
                PlayersBox.Text?.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var players)
            || players is < 0 or > 8)
        {
            StatusText.Text = "Players must be a number from 0 to 8.";
            return;
        }

        try
        {
            var record = new LibraryMetadataRecord
            {
                GameId = _gameId.Trim(),
                Path = _discPath.Trim(),
                Title = TitleBox.Text?.Trim() ?? string.Empty,
                Developer = DeveloperBox.Text?.Trim() ?? string.Empty,
                Publisher = PublisherBox.Text?.Trim() ?? string.Empty,
                ReleaseYear = YearBox.Text?.Trim() ?? string.Empty,
                Genre = GenreBox.Text?.Trim() ?? string.Empty,
                Regions = RegionsBox.Text?.Trim() ?? string.Empty,
                Players = players,
                Description = DescriptionBox.Text?.Trim() ?? string.Empty,
                Media = [.. _media],
            };
            LibraryMetadataStore.Upsert(record, _metadataPath);
            if (_libraryState is not null && !string.IsNullOrWhiteSpace(_discPath))
            {
                string stored = _libraryState.SetNotes(_gameId, _discPath, NotesBox.Text);
                _notesChanged = !string.Equals(stored, _originalNotes, StringComparison.Ordinal);
                if (_notesChanged)
                {
                    LibraryStateStore.Save(_libraryState);
                }
            }

            Close(true);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            _logger.Debug(exception, "Game metadata save failed for {Path}.", _metadataPath);
            StatusText.Text = $"Could not save metadata: {exception.Message}";
        }
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            LibraryMetadataStore.Remove(_gameId, _discPath, _metadataPath);
            Close(true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Debug(exception, "Game metadata clear failed for {Path}.", _metadataPath);
            StatusText.Text = $"Could not clear metadata: {exception.Message}";
        }
    }

    private void OnBrowseCatalogAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(BrowseCatalogAsync, "choosing a metadata catalog");
    }

    private async System.Threading.Tasks.Task BrowseCatalogAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Choose metadata catalog",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Metadata catalog") { Patterns = ["*.json"] },
                ],
            }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            CatalogLocationBox.Text = path;
        }
    }

    private void OnLookupMetadataAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(LookupMetadataAsync, "looking up metadata");
    }

    private async System.Threading.Tasks.Task LookupMetadataAsync()
    {
        var location = CatalogLocationBox.Text?.Trim() ?? string.Empty;
        if (location.Length == 0)
        {
            StatusText.Text = "Enter a catalog URL or path first.";
            return;
        }

        var title = TitleBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            title = string.IsNullOrWhiteSpace(_fallbackTitle) ? _gameId : _fallbackTitle;
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            StatusText.Text = "Enter a title or load a disc before looking up metadata.";
            return;
        }

        try
        {
            var catalogUrl = MetadataCatalogClient.NormalizeCatalogLocation(location);
            using var client = new MetadataCatalogClient();
            MetadataLookupResult result = await client
                .LookupAsync(title, _gameId, catalogUrl, cachePath: null)
                .ConfigureAwait(true);
            if (result.Record is null)
            {
                StatusText.Text = result.Warning ?? "No metadata matched this game.";
                return;
            }

            FillFromRecord(result.Record);
            var source = result.FromCache ? "cached catalog" : "catalog";
            StatusText.Text = result.Warning is null
                ? $"Filled metadata from the {source}."
                : $"Filled metadata from the {source}. {result.Warning}";
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or UnauthorizedAccessException
            or InvalidDataException)
        {
            _logger.Debug(exception, "Game metadata lookup failed.");
            StatusText.Text = $"Metadata lookup failed: {exception.Message}";
        }
    }

    private void FillFromRecord(LibraryMetadataRecord record)
    {
        if (!string.IsNullOrWhiteSpace(record.Title))
        {
            TitleBox.Text = record.Title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(record.Developer))
        {
            DeveloperBox.Text = record.Developer.Trim();
        }

        if (!string.IsNullOrWhiteSpace(record.Publisher))
        {
            PublisherBox.Text = record.Publisher.Trim();
        }

        if (!string.IsNullOrWhiteSpace(record.ReleaseYear))
        {
            YearBox.Text = record.ReleaseYear.Trim();
        }

        if (!string.IsNullOrWhiteSpace(record.Genre))
        {
            GenreBox.Text = record.Genre.Trim();
        }

        if (!string.IsNullOrWhiteSpace(record.Regions))
        {
            RegionsBox.Text = record.Regions.Trim();
        }

        if (record.Players > 0)
        {
            PlayersBox.Text = record.Players.ToString(CultureInfo.InvariantCulture);
        }

        if (!string.IsNullOrWhiteSpace(record.Description))
        {
            DescriptionBox.Text = record.Description.Trim();
        }
    }

    private void OnAddMediaAsync(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(AddMediaAsync, "attaching media");
    }

    private async System.Threading.Tasks.Task AddMediaAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Attach media",
                AllowMultiple = true,
            }).ConfigureAwait(true);
        foreach (IStorageFile file in files)
        {
            var path = file.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var fullPath = Path.GetFullPath(path);
            if (!_media.Any(existing => string.Equals(
                    existing,
                    fullPath,
                    StringComparison.OrdinalIgnoreCase)))
            {
                _media.Add(fullPath);
            }
        }

        MediaList.ItemsSource = null;
        MediaList.ItemsSource = _media;
    }

    private void OnRemoveMediaClick(object? sender, RoutedEventArgs e)
    {
        if (MediaList.SelectedItem is string selected)
        {
            _ = _media.Remove(selected);
            MediaList.ItemsSource = null;
            MediaList.ItemsSource = _media;
        }
    }

    private void OnOpenMediaClick(object? sender, RoutedEventArgs e)
    {
        if (MediaList.SelectedItem is not string selected)
        {
            return;
        }

        try
        {
            Process? process = Process.Start(new ProcessStartInfo(selected)
            {
                UseShellExecute = true,
            });
            if (process is null)
            {
                StatusText.Text = "The selected media file could not be opened.";
                return;
            }

            process.Dispose();
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or FileNotFoundException)
        {
            StatusText.Text = $"The selected media file could not be opened: {exception.Message}";
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
