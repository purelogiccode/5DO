using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FiveDo.Host;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>One row shown by the game patch manager.</summary>
public sealed class GamePatchRow
{
    /// <summary>Initializes a row from a resolved patch entry.</summary>
    /// <param name="entry">Resolved entry.</param>
    /// <param name="status">Optional verification status.</param>
    public GamePatchRow(GamePatchEntry entry, string status = "")
    {
        ArgumentNullException.ThrowIfNull(entry);
        Entry = entry;
        Status = status;
    }

    /// <summary>Gets the resolved entry.</summary>
    public GamePatchEntry Entry { get; }

    /// <summary>Gets the entry ID.</summary>
    public string Id => Entry.Id;

    /// <summary>Gets or sets a value indicating whether the patch is enabled.</summary>
    public bool Enabled
    {
        get => Entry.Enabled;
        set => Entry.Enabled = value;
    }

    /// <summary>Gets a value indicating whether the entry belongs to the shared document.</summary>
    public bool IsGlobal => string.Equals(Entry.Origin, "global", StringComparison.Ordinal);

    /// <summary>Gets the primary display line.</summary>
    public string Title => string.IsNullOrWhiteSpace(Entry.Name) ? Entry.Id : Entry.Name;

    /// <summary>Gets the secondary display line.</summary>
    public string Subtitle
    {
        get
        {
            var parts = new List<string>
            {
                Entry.Kind == GamePatchKind.Ram
                    ? "ram code"
                    : Entry.Format.ToString().ToLowerInvariant(),
                $"order {Entry.Order}",
                IsGlobal ? "global" : "game",
            };
            if (!string.IsNullOrWhiteSpace(Entry.Group))
            {
                parts.Add(Entry.Group);
            }

            if (Entry.Enabled)
            {
                parts.Add("enabled");
            }

            return string.Join(" - ", parts);
        }
    }

    /// <summary>Gets or sets the verification status, or an empty string.</summary>
    public string Status { get; set; }

    /// <summary>Gets a value indicating whether a status line should be shown.</summary>
    public bool HasStatus => Status.Length > 0;
}

/// <summary>
/// Lists, imports, orders, enables, disables, removes, and verifies the in-memory patch
/// entries for one game.
/// </summary>
public partial class GamePatchesWindow : Window
{
    private readonly string _gameId;
    private readonly string _patchDirectory;
    private readonly string? _discPath;
    private readonly Action? _changed;
    private string? _selectedId;
    private bool _modified;

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public GamePatchesWindow()
        : this(
            string.Empty,
            "No game",
            Path.Combine(Path.GetTempPath(), "5do-game-patches-preview"),
            null)
    {
    }

    /// <summary>Creates the patch manager for one game.</summary>
    /// <param name="gameId">3DO game ID.</param>
    /// <param name="gameName">Game name shown in the header.</param>
    /// <param name="patchDirectory">Directory that owns patch documents and files.</param>
    /// <param name="changed">Optional callback invoked after a successful edit.</param>
    /// <param name="discPath">Optional clean disc used for source/target validation.</param>
    public GamePatchesWindow(
        string gameId,
        string gameName,
        string patchDirectory,
        Action? changed,
        string? discPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patchDirectory);
        InitializeComponent();
        _gameId = GamePatchStore.NormalizeGameId(gameId);
        _patchDirectory = GamePatchStore.ResolveDirectory(patchDirectory);
        _discPath = discPath;
        _changed = changed;
        HeaderText.Text = string.IsNullOrWhiteSpace(gameName)
            ? "Game Patches"
            : $"Game Patches - {gameName}";
        PathText.Text = _patchDirectory;
        Reload();
    }

    private void Reload(string? status = null, Dictionary<string, string>? statuses = null)
    {
        GamePatchResolution resolution = GamePatchStore.Resolve(_patchDirectory, _gameId);
        var rows = new List<GamePatchRow>(resolution.Entries.Count);
        foreach (GamePatchEntry entry in resolution.Entries)
        {
            var entryStatus = statuses is not null && statuses.TryGetValue(entry.Id, out var known)
                ? known
                : string.Empty;
            rows.Add(new GamePatchRow(entry, entryStatus));
        }

        PatchList.ItemsSource = rows;
        GamePatchRow? selected = rows.FirstOrDefault(
            row => string.Equals(row.Id, _selectedId, StringComparison.Ordinal));
        if (selected is not null)
        {
            PatchList.SelectedItem = selected;
        }

        StatusText.Text = status
            ?? (resolution.IsValid
                ? $"{rows.Count} patch entr{(rows.Count == 1 ? "y" : "ies")}."
                : string.Join(" ", resolution.Errors));
        UpdateDetails((GamePatchRow?)PatchList.SelectedItem);
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _ = sender;
        _ = e;
        UpdateDetails(PatchList.SelectedItem as GamePatchRow);
    }

    private void UpdateDetails(GamePatchRow? row)
    {
        _selectedId = row?.Id;
        if (row is null)
        {
            DetailNameText.Text = "No patch selected.";
            DetailGroupText.Text = string.Empty;
            DetailAuthorText.Text = string.Empty;
            DetailNotesText.Text = string.Empty;
            DetailFileText.Text = string.Empty;
            DetailHashText.Text = string.Empty;
            return;
        }

        GamePatchEntry entry = row.Entry;
        DetailNameText.Text = row.Title;
        var kind = entry.Kind == GamePatchKind.Ram
            ? "RAM code"
            : entry.Format.ToString().ToLowerInvariant();
        DetailGroupText.Text = string.IsNullOrWhiteSpace(entry.Group)
            ? $"Kind: {kind}"
            : $"Kind: {kind} - Group: {entry.Group}";
        DetailAuthorText.Text = string.IsNullOrWhiteSpace(entry.Author)
            ? string.Empty
            : $"Author: {entry.Author}";
        DetailNotesText.Text = string.IsNullOrWhiteSpace(entry.Notes)
            ? string.Empty
            : entry.Notes;
        DetailFileText.Text = entry.Kind == GamePatchKind.Ram
            ? entry.Code
            : entry.File;
        DetailHashText.Text = entry.Kind == GamePatchKind.Ram
            ? string.Empty
            : $"SHA-256: {entry.Sha256}";
    }

    private void OnNew(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(NewPatchAsync, "creating a game patch");
    }

    private async Task NewPatchAsync()
    {
        var editor = new GamePatchEditorWindow(
            null,
            _gameId,
            _patchDirectory,
            _discPath);
        if (await editor.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            MarkChanged();
            Reload($"Created '{editor.Entry?.Name ?? "patch"}'.");
        }
    }

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(EditPatchAsync, "editing a game patch");
    }

    private async Task EditPatchAsync()
    {
        if (PatchList.SelectedItem is not GamePatchRow row)
        {
            StatusText.Text = "Select a patch first.";
            return;
        }

        var editor = new GamePatchEditorWindow(
            row.Entry,
            _gameId,
            _patchDirectory,
            _discPath,
            row.IsGlobal);
        if (await editor.ShowDialog<bool>(this).ConfigureAwait(true))
        {
            MarkChanged();
            Reload($"Updated '{editor.Entry?.Name ?? row.Title}'.");
        }
    }

    private void OnValidate(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (PatchList.SelectedItem is not GamePatchRow row)
        {
            StatusText.Text = "Select a patch first.";
            return;
        }

        GamePatchValidationResult result = GamePatchValidation.Validate(
            _patchDirectory,
            row.Entry,
            _discPath);
        StatusText.Text = result.Message;
    }

    private void OnPatchToggled(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: GamePatchRow row } box)
        {
            return;
        }

        bool enabled = box.IsChecked == true;
        try
        {
            if (!GamePatchStore.SetEnabled(
                    _patchDirectory,
                    _gameId,
                    row.Id,
                    enabled,
                    row.IsGlobal))
            {
                Reload($"Patch '{row.Id}' was not found.");
                return;
            }

            MarkChanged();
            Reload(enabled ? $"Enabled '{row.Title}'." : $"Disabled '{row.Title}'.");
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Reload(exception.Message);
        }
    }

    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(AddPatchAsync, "importing a game patch");
    }

    private async Task AddPatchAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Import a game patch",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("Disc patches")
                    {
                        Patterns = ["*.ips", "*.bps", "*.xdelta", "*.xdelta3", "*.vcdiff", "*.delta"],
                    },
                ],
            }).ConfigureAwait(true);
        var imported = 0;
        foreach (IStorageFile file in files)
        {
            var path = file.TryGetLocalPath();
            if (path is null)
            {
                continue;
            }

            try
            {
                _ = GamePatchStore.Import(
                    _patchDirectory,
                    path,
                    _gameId,
                    new GamePatchImportOptions { Enabled = true });
                imported++;
            }
            catch (Exception exception) when (exception is IOException
                or InvalidDataException
                or UnauthorizedAccessException
                or DiscPatchException
                or ArgumentException)
            {
                StatusText.Text = exception.Message;
                return;
            }
        }

        if (imported > 0)
        {
            MarkChanged();
            Reload($"Imported {imported} patch file(s).");
        }
    }

    private void OnEnable(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        SetSelectedEnabled(true);
    }

    private void OnDisable(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        SetSelectedEnabled(false);
    }

    private void SetSelectedEnabled(bool enabled)
    {
        if (PatchList.SelectedItem is not GamePatchRow row)
        {
            StatusText.Text = "Select a patch first.";
            return;
        }

        try
        {
            if (!GamePatchStore.SetEnabled(
                    _patchDirectory,
                    _gameId,
                    row.Id,
                    enabled,
                    row.IsGlobal))
            {
                Reload($"Patch '{row.Id}' was not found.");
                return;
            }

            MarkChanged();
            Reload(enabled ? $"Enabled '{row.Title}'." : $"Disabled '{row.Title}'.");
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Reload(exception.Message);
        }
    }

    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (PatchList.SelectedItem is not GamePatchRow row)
        {
            StatusText.Text = "Select a patch first.";
            return;
        }

        try
        {
            if (!GamePatchStore.Remove(_patchDirectory, _gameId, row.Id, row.IsGlobal))
            {
                Reload($"Patch '{row.Id}' was not found.");
                return;
            }

            MarkChanged();
            _selectedId = null;
            Reload($"Removed '{row.Title}'. The imported file was kept.");
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            Reload(exception.Message);
        }
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        MoveSelected(-1);
    }

    private void OnMoveDown(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        MoveSelected(1);
    }

    private void MoveSelected(int direction)
    {
        if (PatchList.SelectedItem is not GamePatchRow row)
        {
            StatusText.Text = "Select a patch first.";
            return;
        }

        if (row.IsGlobal)
        {
            StatusText.Text = "Shared global entries are ordered from the CLI.";
            return;
        }

        GamePatchDocument document = GamePatchStore.Load(_patchDirectory, _gameId);
        List<GamePatchEntry> ordered = [.. document.Patches
            .OrderBy(entry => entry.Order)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)];
        int index = ordered.FindIndex(entry => string.Equals(entry.Id, row.Id, StringComparison.Ordinal));
        int target = index + direction;
        if (index < 0 || target < 0 || target >= ordered.Count)
        {
            StatusText.Text = "The patch is already at the end of the order.";
            return;
        }

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Order = i * 10;
        }

        document.Patches = ordered;
        GamePatchStore.Save(_patchDirectory, document);
        MarkChanged();
        Reload($"Moved '{row.Title}' {(direction < 0 ? "up" : "down")}.");
    }

    private void OnVerify(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        var statuses = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (GamePatchRow row in PatchList.ItemsSource?.Cast<GamePatchRow>() ?? [])
        {
            GamePatchVerification verification = GamePatchStore.Verify(_patchDirectory, row.Entry);
            statuses[row.Id] = verification.Exists && verification.HashMatches
                ? "Verified."
                : verification.Message;
        }

        Reload("Verified every patch file.", statuses);
    }

    private void OnExport(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(ExportDocumentAsync, "exporting a patch document");
    }

    private async Task ExportDocumentAsync()
    {
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = "Export patch document",
                SuggestedFileName = $"{_gameId}-patches.json",
                DefaultExtension = "json",
                FileTypeChoices =
                [
                    new FilePickerFileType("Patch documents") { Patterns = ["*.json"] },
                ],
            }).ConfigureAwait(true);
        string? path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        try
        {
            GamePatchDocument document = GamePatchStore.Load(_patchDirectory, _gameId);
            GamePatchStore.ExportDocument(path, document);
            StatusText.Text = $"Exported {document.Patches.Count} patch entr{(document.Patches.Count == 1 ? "y" : "ies")} to {path}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void OnImport(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(ImportDocumentAsync, "importing a patch document");
    }

    private async Task ImportDocumentAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Import patch document",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Patch documents") { Patterns = ["*.json"] },
                ],
            }).ConfigureAwait(true);
        string? path = files.Count == 0 ? null : files[0].TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        try
        {
            GamePatchDocument document = GamePatchStore.ImportDocument(path);
            foreach (GamePatchEntry entry in document.Patches)
            {
                _ = GamePatchStore.SaveEntry(_patchDirectory, _gameId, entry);
            }

            MarkChanged();
            Reload($"Imported {document.Patches.Count} patch entr{(document.Patches.Count == 1 ? "y" : "ies")}. Files must already exist in the patch directory.");
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        Close(_modified);
    }

    private void MarkChanged()
    {
        _modified = true;
        _changed?.Invoke();
    }
}
