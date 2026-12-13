using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FiveDo.Host;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Creates or edits one runtime game-patch entry.</summary>
public partial class GamePatchEditorWindow : Window
{
    private readonly string _gameId;
    private readonly string _patchDirectory;
    private readonly string? _discPath;
    private readonly bool _global;
    private readonly GamePatchEntry? _original;

    /// <summary>Creates an empty window for XAML preview.</summary>
    public GamePatchEditorWindow()
        : this(
            null,
            string.Empty,
            Path.Combine(Path.GetTempPath(), "5do-game-patches-preview"),
            null)
    {
    }

    /// <summary>Creates an editor for one patch entry.</summary>
    /// <param name="entry">Existing entry, or <see langword="null"/> for a new entry.</param>
    /// <param name="gameId">3DO game ID that owns the per-game document.</param>
    /// <param name="patchDirectory">Directory that owns patch documents and files.</param>
    /// <param name="discPath">Optional clean ISO/IMG used for validation.</param>
    /// <param name="global">Whether an existing entry belongs to <c>global.json</c>.</param>
    public GamePatchEditorWindow(
        GamePatchEntry? entry,
        string gameId,
        string patchDirectory,
        string? discPath,
        bool global = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patchDirectory);
        InitializeComponent();
        _gameId = GamePatchStore.NormalizeGameId(gameId);
        _patchDirectory = GamePatchStore.ResolveDirectory(patchDirectory);
        _discPath = discPath;
        _global = global;
        _original = entry?.Clone();

        if (_original is null)
        {
            KindBox.SelectedIndex = 0;
            EnabledCheck.IsChecked = true;
            OrderBox.Text = "0";
            return;
        }

        KindBox.SelectedIndex = _original.Kind == GamePatchKind.Ram ? 1 : 0;
        KindBox.IsEnabled = false;
        NameBox.Text = _original.Name;
        GroupBox.Text = _original.Group;
        AuthorBox.Text = _original.Author;
        NotesBox.Text = _original.Notes;
        OrderBox.Text = _original.Order.ToString(System.Globalization.CultureInfo.InvariantCulture);
        EnabledCheck.IsChecked = _original.Enabled;
        FilePathBox.Text = _original.File;
        CodeBox.Text = _original.Code;
        if (_original.Kind == GamePatchKind.Disc)
        {
            FilePathBox.IsReadOnly = true;
            BrowseButton.IsEnabled = false;
            FileInfoText.Text = _original.File;
        }
    }

    /// <summary>Gets the saved or edited entry after the dialog closes with a result.</summary>
    public GamePatchEntry? Entry { get; private set; }

    private GamePatchKind SelectedKind =>
        KindBox.SelectedIndex == 1 ? GamePatchKind.Ram : GamePatchKind.Disc;

    private void OnKindChanged(object? sender, SelectionChangedEventArgs e)
    {
        _ = sender;
        _ = e;
        bool ram = SelectedKind == GamePatchKind.Ram;
        DiscPanel.IsVisible = !ram;
        RamPanel.IsVisible = ram;
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Choose a disc patch",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Disc patches")
                    {
                        Patterns = ["*.ips", "*.bps", "*.xdelta", "*.xdelta3", "*.vcdiff", "*.delta"],
                    },
                ],
            }).ConfigureAwait(true);
        string? path = files.Count == 0 ? null : files[0].TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        FilePathBox.Text = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            NameBox.Text = Path.GetFileNameWithoutExtension(path);
        }

        try
        {
            byte[] patch = File.ReadAllBytes(path);
            FileInfoText.Text = $"{DiscPatch.DetectFormat(patch)} patch, {patch.Length:N0} bytes.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or DiscPatchException)
        {
            FileInfoText.Text = exception.Message;
        }
    }

    private void OnValidate(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        try
        {
            GamePatchEntry entry = BuildEntry();
            if (_original is null && entry.Kind == GamePatchKind.Disc)
            {
                StatusText.Text = "Save the patch first; importing validates the file.";
                return;
            }

            GamePatchValidationResult result = GamePatchValidation.Validate(
                _patchDirectory,
                entry,
                _discPath);
            StatusText.Text = result.SourceSha256 is null || result.TargetSha256 is null
                ? result.Message
                : $"{result.Message} Clean SHA-256 {result.SourceSha256}; patched SHA-256 {result.TargetSha256}.";
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or DiscPatchException
            or ArgumentException
            or FormatException)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        try
        {
            GamePatchEntry entry = BuildEntry();
            if (entry.Kind == GamePatchKind.Disc)
            {
                if (_original is null)
                {
                    string path = FilePathBox.Text?.Trim() ?? string.Empty;
                    if (path.Length == 0 || !File.Exists(path))
                    {
                        StatusText.Text = "Choose an existing IPS, BPS, or xdelta3 patch file.";
                        return;
                    }

                    Entry = GamePatchStore.Import(
                        _patchDirectory,
                        path,
                        _gameId,
                        new GamePatchImportOptions
                        {
                            Name = entry.Name,
                            Group = entry.Group,
                            Author = entry.Author,
                            Notes = entry.Notes,
                            Enabled = entry.Enabled,
                            Order = entry.Order > 0 ? entry.Order : null,
                        });
                }
                else
                {
                    Entry = GamePatchStore.SaveEntry(
                        _patchDirectory,
                        _gameId,
                        entry,
                        _global);
                }
            }
            else
            {
                Entry = GamePatchStore.SaveEntry(
                    _patchDirectory,
                    _gameId,
                    entry,
                    _global);
            }

            Close(true);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or DiscPatchException
            or ArgumentException
            or FormatException)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        Close(false);
    }

    private GamePatchEntry BuildEntry()
    {
        var name = NameBox.Text?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new FormatException("A patch name is required.");
        }

        if (!int.TryParse(
                OrderBox.Text?.Trim(),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out int order)
            || order < 0)
        {
            throw new FormatException("Order must be a non-negative number.");
        }

        var entry = _original?.Clone() ?? new GamePatchEntry();
        entry.Kind = SelectedKind;
        entry.Name = name;
        entry.Group = GroupBox.Text?.Trim() ?? string.Empty;
        entry.Author = AuthorBox.Text?.Trim() ?? string.Empty;
        entry.Notes = NotesBox.Text?.Trim() ?? string.Empty;
        entry.Order = order;
        entry.Enabled = EnabledCheck.IsChecked == true;
        if (entry.Kind == GamePatchKind.Ram)
        {
            entry.Code = CodeBox.Text?.Trim() ?? string.Empty;
            entry.File = string.Empty;
            entry.Sha256 = string.Empty;
            entry.SourceSha256 = string.Empty;
            entry.TargetSha256 = string.Empty;
            if (entry.Code.Length == 0)
            {
                throw new FormatException("A RAM code is required.");
            }
        }
        else if (_original is null)
        {
            entry.File = FilePathBox.Text?.Trim() ?? string.Empty;
        }

        return entry;
    }
}
