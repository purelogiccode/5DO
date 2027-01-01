using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;
using FiveDo.Tas;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Loads a 5DO movie and edits controller states on individual frames for every recorded
/// player slot.
/// </summary>
public partial class MovieEditorWindow : Window
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
    private readonly ObservableCollection<MovieFrameRow> _rows = [];
    private readonly (CheckBox Box, ControllerButton Button)[] _buttons;
    private Movie? _movie;
    private string? _path;
    private int _playerIndex;

    /// <summary>Creates the movie editor.</summary>
    public MovieEditorWindow()
    {
        InitializeComponent();
        FrameList.ItemsSource = _rows;
        _buttons =
        [
            (AButton, ControllerButton.A),
            (BButton, ControllerButton.B),
            (CButton, ControllerButton.C),
            (PButton, ControllerButton.P),
            (XButton, ControllerButton.X),
            (LButton, ControllerButton.L),
            (RButton, ControllerButton.R),
            (UpButton, ControllerButton.Up),
            (DownButton, ControllerButton.Down),
            (LeftButton, ControllerButton.Left),
            (RightButton, ControllerButton.Right),
        ];
        PlayerCombo.ItemsSource = Enumerable.Range(1, PbusEncoder.MaxControllers).ToArray();
        PlayerCombo.SelectedIndex = 0;
        UpdatePlayerLabel();
        UpdateStatus();
    }

    private void OnLoadClick(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(LoadAsync, "loading a movie");
    }

    private async Task LoadAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open 5DO movie",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("5DO TAS movie") { Patterns = ["*.5domovie"] },
            ],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            Movie movie = MovieFile.Load(path);
            _movie = movie;
            _path = path;
            Refresh(0);
            PathText.Text = path;
            SaveButton.IsEnabled = true;
            StatusText.Text = $"Loaded {movie.FrameCount} frames (start {movie.Header.StartFrame}).";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            _logger.Debug(exception, "Movie load failed for {Path}.", path);
            StatusText.Text = $"Could not load the movie: {exception.Message}";
        }
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(SaveAsync, "saving a movie");
    }

    private async Task SaveAsync()
    {
        if (_movie is null)
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save edited movie",
            SuggestedFileName = string.IsNullOrWhiteSpace(_path)
                ? "edited.5domovie"
                : Path.GetFileNameWithoutExtension(_path) + "-edited.5domovie",
            DefaultExtension = "5domovie",
            FileTypeChoices =
            [
                new FilePickerFileType("5DO TAS movie") { Patterns = ["*.5domovie"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            MovieFile.Save(path, _movie);
            _path = path;
            PathText.Text = path;
            StatusText.Text = $"Saved {_movie.FrameCount} frames to {Path.GetFileName(path)}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Debug(exception, "Movie save failed for {Path}.", path);
            StatusText.Text = $"Could not save the movie: {exception.Message}";
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        bool selected = FrameList.SelectedItem is MovieFrameRow;
        ApplyButton.IsEnabled = selected;
        InsertButton.IsEnabled = selected;
        DeleteButton.IsEnabled = selected;
        TrimButton.IsEnabled = selected;
        if (FrameList.SelectedItem is MovieFrameRow row)
        {
            SetButtons(row.GetPlayer(_playerIndex));
        }
    }

    private void OnPlayerChanged(object? sender, SelectionChangedEventArgs e)
    {
        _playerIndex = Math.Clamp(PlayerCombo.SelectedIndex, 0, PbusEncoder.MaxControllers - 1);
        UpdatePlayerLabel();
        if (FrameList.SelectedItem is MovieFrameRow row)
        {
            SetButtons(row.GetPlayer(_playerIndex));
        }
    }

    private void UpdatePlayerLabel()
    {
        if (PlayerButtonsText is not null)
        {
            PlayerButtonsText.Text = $"Player {_playerIndex + 1} buttons";
        }
    }

    private void OnApplyClick(object? sender, RoutedEventArgs e)
    {
        if (_movie is null || FrameList.SelectedItem is not MovieFrameRow row)
        {
            return;
        }

        ControllerState state = ControllerState.Empty;
        foreach (var (box, button) in _buttons)
        {
            if (box.IsChecked == true)
            {
                state = state.With(button);
            }
        }

        ControllerState[] controllers = _movie.GetControllers(row.Index);
        controllers[_playerIndex] = state;
        try
        {
            _movie = MovieEditor.SetFrame(_movie, row.Index, controllers);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            StatusText.Text = $"Could not edit the frame: {exception.Message}";
            return;
        }

        RefreshRow(row.Index);
        StatusText.Text =
            $"Player {_playerIndex + 1}, frame {row.Index}: {PbusDecoder.FormatButtons(state)}.";
    }

    private void OnInsertClick(object? sender, RoutedEventArgs e)
    {
        if (_movie is null || FrameList.SelectedItem is not MovieFrameRow row)
        {
            return;
        }

        ControllerState[] controllers = _movie.GetControllers(row.Index);
        try
        {
            _movie = MovieEditor.InsertFrame(_movie, row.Index + 1, controllers);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            StatusText.Text = $"Could not insert a frame: {exception.Message}";
            return;
        }

        Refresh(row.Index + 1);
        StatusText.Text = $"Inserted a frame after {row.Index}; {_movie.FrameCount} total.";
    }

    private void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_movie is null || FrameList.SelectedItem is not MovieFrameRow row)
        {
            return;
        }

        _movie = MovieEditor.RemoveFrame(_movie, row.Index);
        Refresh(Math.Min(row.Index, _movie.FrameCount - 1));
        StatusText.Text = $"Removed frame {row.Index}; {_movie.FrameCount} total.";
    }

    private void OnTrimClick(object? sender, RoutedEventArgs e)
    {
        if (_movie is null || FrameList.SelectedItem is not MovieFrameRow row)
        {
            return;
        }

        _movie = MovieEditor.Trim(_movie, row.Index + 1);
        Refresh(row.Index);
        StatusText.Text = $"Trimmed to {_movie.FrameCount} frames.";
    }

    private void RefreshRow(int index)
    {
        if (_movie is null || index < 0 || index >= _rows.Count)
        {
            return;
        }

        _rows[index] = new MovieFrameRow(index, _movie.GetControllers(index));
        FrameList.SelectedIndex = index;
        if (FrameList.SelectedItem is MovieFrameRow selected)
        {
            FrameList.ScrollIntoView(selected);
        }

        UpdateStatus();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void Refresh(int selectedIndex)
    {
        _rows.Clear();
        if (_movie is not null)
        {
            for (var i = 0; i < _movie.FrameCount; i++)
            {
                _rows.Add(new MovieFrameRow(i, _movie.GetControllers(i)));
            }
        }

        if (_rows.Count > 0)
        {
            FrameList.SelectedIndex = Math.Clamp(selectedIndex, 0, _rows.Count - 1);
            FrameList.ScrollIntoView(FrameList.SelectedItem!);
        }

        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_rows.Count == 0 && _movie is not null)
        {
            StatusText.Text = "The movie has no frames.";
        }
        else if (_movie is null)
        {
            StatusText.Text = "Open a .5domovie file to edit frames.";
        }

        SaveButton.IsEnabled = _movie is not null;
    }

    private void SetButtons(ControllerState state)
    {
        foreach (var (box, button) in _buttons)
        {
            box.IsChecked = state.IsDown(button);
        }
    }
}

/// <summary>One row in the movie frame list.</summary>
public sealed class MovieFrameRow
{
    private readonly ControllerState[] _controllers;

    /// <summary>Initializes a row.</summary>
    /// <param name="index">Zero-based frame index.</param>
    /// <param name="controllers">Controller states, player 1 first.</param>
    public MovieFrameRow(int index, IReadOnlyList<ControllerState> controllers)
    {
        ArgumentNullException.ThrowIfNull(controllers);
        Index = index;
        _controllers = new ControllerState[PbusEncoder.MaxControllers];
        for (var i = 0; i < _controllers.Length; i++)
        {
            _controllers[i] = i < controllers.Count ? controllers[i] : ControllerState.Empty;
        }

        FrameText = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var parts = new List<string>();
        for (var i = 0; i < _controllers.Length; i++)
        {
            if (_controllers[i].IsPressed)
            {
                parts.Add($"P{i + 1} {PbusDecoder.FormatButtons(_controllers[i])}");
            }
        }

        Caption = parts.Count == 0 ? "(no buttons)" : string.Join("; ", parts);
    }

    /// <summary>Gets the zero-based frame index.</summary>
    public int Index { get; }

    /// <summary>Gets one player's controller state.</summary>
    /// <param name="player">Zero-based player index.</param>
    /// <returns>The controller state, or an empty state outside the stored range.</returns>
    public ControllerState GetPlayer(int player)
    {
        return player >= 0 && player < _controllers.Length
            ? _controllers[player]
            : ControllerState.Empty;
    }

    /// <summary>Gets the frame index text.</summary>
    public string FrameText { get; }

    /// <summary>Gets the formatted button caption.</summary>
    public string Caption { get; }
}
