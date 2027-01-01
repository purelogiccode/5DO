using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FiveDo.Host.M2;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Dialog that selects a 3DO M2 board, ROM ZIP, and optional disc image before booting
/// the pure C# M2 sibling core.
/// </summary>
internal sealed class M2LaunchWindow : Window
{
    private readonly ComboBox _boardBox;
    private readonly TextBox _romZipBox;
    private readonly TextBox _discBox;
    private readonly TextBlock _errorText;
    private readonly Button _startButton;

    /// <summary>Creates the 3DO M2 launch dialog.</summary>
    public M2LaunchWindow()
    {
        Title = "Boot 3DO M2 Set";
        Width = 620;
        Height = 320;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var title = new TextBlock
        {
            Text = "3DO M2 sibling core (Konami M2 arcade / FZ-35S)",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
        };
        var hint = new TextBlock
        {
            Text = "Choose the MAME set ROM ZIP (for example polystar.zip) and its CHD/ISO disc. "
                + "No BIOS, ROM, or game images are bundled with 5DO.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
        };

        _boardBox = new ComboBox
        {
            ItemsSource = M2BoardCatalog.Boards,
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        ToolTip.SetTip(_boardBox, "Select the 3DO M2 board/set matching the ROM ZIP and disc.");

        _romZipBox = new TextBox
        {
            PlaceholderText = "Path to M2 ROM ZIP (for example polystar.zip)",
            Margin = new Thickness(0, 0, 8, 0),
        };
        var romBrowse = new Button { Content = "Browse..." };
        romBrowse.Click += (_, _) => AsyncEvent.Run(BrowseRomAsync, "choosing a 3DO M2 ROM ZIP");
        var romRow = MakeRow(_romZipBox, romBrowse);

        _discBox = new TextBox
        {
            PlaceholderText = "Optional disc image (.chd, .iso, .cue, .bin)",
            Margin = new Thickness(0, 0, 8, 0),
        };
        var discBrowse = new Button { Content = "Browse..." };
        discBrowse.Click += (_, _) => AsyncEvent.Run(BrowseDiscAsync, "choosing a 3DO M2 disc image");
        var discRow = MakeRow(_discBox, discBrowse);

        _errorText = new TextBlock
        {
            Text = string.Empty,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.IndianRed,
            MinHeight = 32,
        };

        _startButton = new Button
        {
            Content = "Boot 3DO M2 Set",
            IsDefault = true,
        };
        _startButton.Classes.Add("accent");
        _startButton.Click += (_, _) => Boot();
        var cancel = new Button
        {
            Content = "Cancel",
            IsCancel = true,
        };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_startButton);

        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 10,
        };
        panel.Children.Add(title);
        panel.Children.Add(hint);
        panel.Children.Add(MakeLabeledRow("Board:", _boardBox));
        panel.Children.Add(MakeLabeledRow("ROM ZIP:", romRow));
        panel.Children.Add(MakeLabeledRow("Disc image:", discRow));
        panel.Children.Add(_errorText);
        panel.Children.Add(buttons);
        Content = panel;
    }

    /// <summary>Shows the dialog and returns loaded M2 media, or null when canceled.</summary>
    /// <param name="owner">Owner window.</param>
    /// <returns>The loaded media ready for an <see cref="M2Window"/>.</returns>
    public static async Task<M2LoadedMedia?> ShowAsync(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var dialog = new M2LaunchWindow();
        return await dialog.ShowDialog<M2LoadedMedia?>(owner).ConfigureAwait(true);
    }

    private async Task BrowseRomAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose 3DO M2 ROM ZIP",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("MAME M2 ROM ZIP") { Patterns = ["*.zip"] },
            ],
        }).ConfigureAwait(true);
        if (files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                _romZipBox.Text = path;
                if (M2BoardCatalog.TryResolve(path, out M2BoardDescriptor board))
                {
                    for (int i = 0; i < M2BoardCatalog.Boards.Count; i++)
                    {
                        if (ReferenceEquals(M2BoardCatalog.Boards[i], board))
                        {
                            _boardBox.SelectedIndex = i;
                            break;
                        }
                    }
                }
            }
        }
    }

    private async Task BrowseDiscAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose 3DO M2 disc image",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("3DO M2 disc image")
                {
                    Patterns = ["*.chd", "*.iso", "*.cue", "*.bin"],
                },
            ],
        }).ConfigureAwait(true);
        if (files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                _discBox.Text = path;
            }
        }
    }

    private void Boot()
    {
        string romZip = _romZipBox.Text?.Trim() ?? string.Empty;
        if (romZip.Length == 0)
        {
            ShowError("Choose a 3DO M2 ROM ZIP first.");
            return;
        }

        if (_boardBox.SelectedItem is not M2BoardDescriptor board)
        {
            ShowError("Select a 3DO M2 board.");
            return;
        }

        string? disc = string.IsNullOrWhiteSpace(_discBox.Text) ? null : _discBox.Text.Trim();
        try
        {
            M2LoadedMedia media = M2MediaLoader.Load(romZip, disc, board.SetName);
            Close(media);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            ShowError(exception.Message);
        }
    }

    private void ShowError(string message)
    {
        _errorText.Text = message;
    }

    private static Grid MakeRow(Control primary, Control button)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
        };
        Grid.SetColumn(primary, 0);
        Grid.SetColumn(button, 1);
        grid.Children.Add(primary);
        grid.Children.Add(button);
        return grid;
    }

    private static Grid MakeLabeledRow(string label, Control control)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("110,*"),
        };
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(text, 0);
        Grid.SetColumn(control, 1);
        if (control is ComboBox combo)
        {
            combo.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        grid.Children.Add(text);
        grid.Children.Add(control);
        return grid;
    }
}
