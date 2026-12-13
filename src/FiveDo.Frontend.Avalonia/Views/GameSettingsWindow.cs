using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using FiveDo.Host;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Edits the safe per-game presentation and audio overrides.</summary>
public sealed class GameSettingsWindow : Window
{
    private static readonly string[] BooleanValues = ["true", "false"];
    private static readonly string[] UseGlobalValues = ["Use global"];

    private readonly AppSettings _settings;
    private readonly string _gameId;
    private readonly Action? _changed;
    private readonly List<OverrideRow> _rows = [];

    /// <summary>Creates the per-game settings page.</summary>
    /// <param name="settings">Live settings object; edits are saved on Apply.</param>
    /// <param name="gameId">3DO game ID.</param>
    /// <param name="gameName">Game name shown in the header.</param>
    /// <param name="changed">Optional callback invoked after a successful save.</param>
    public GameSettingsWindow(
        AppSettings settings,
        string gameId,
        string gameName,
        Action? changed = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _gameId = gameId;
        _changed = changed;
        Title = "Per-Game Settings";
        Width = 720;
        Height = 620;
        MinWidth = 620;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Per-Game Settings - {gameName}",
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Choose an override or leave the setting on Use global. Changes are saved to settings.json and apply the next time the disc opens.",
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
        });

        AddCombo(panel, "Renderer", "renderer", Enum.GetNames<VideoRendererKind>());
        AddCombo(panel, "Output resolution", "output", Enum.GetNames<OutputResolution>());
        AddCombo(panel, "Filter", "filter", Enum.GetNames<VideoFilter>());
        AddCombo(panel, "Aspect", "aspect", Enum.GetNames<AspectMode>());
        AddCombo(panel, "VSync (where supported)", "vsync", BooleanValues);
        AddText(panel, "Output device", "audio-device", "Default");
        AddText(panel, "Volume", "volume", null);
        AddText(
            panel,
            "Input devices",
            "input-devices",
            string.Join(",", _settings.ResolveInputDevices(_gameId)));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var apply = new Button { Content = "Apply", IsDefault = true };
        ToolTip.SetTip(apply, "Save the per-game overrides.");
        apply.Click += OnApply;
        var reset = new Button { Content = "Reset All" };
        ToolTip.SetTip(reset, "Remove every safe per-game override.");
        reset.Click += OnReset;
        var close = new Button { Content = "Close", IsCancel = true };
        ToolTip.SetTip(close, "Close without saving.");
        close.Click += (_, _) => Close(false);
        buttons.Children.Add(apply);
        buttons.Children.Add(reset);
        buttons.Children.Add(close);
        panel.Children.Add(buttons);

        Content = new ScrollViewer { Content = panel };
        LoadOverrides();
    }

    private void AddCombo(
        StackPanel panel,
        string label,
        string key,
        IReadOnlyList<string> values)
    {
        var combo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = UseGlobalValues.Concat(values).ToArray(),
        };
        ToolTip.SetTip(combo, $"Override {label} for this game, or use the global value.");
        AddRow(panel, label, key, combo, new ComboAccessor(combo));
    }

    private void AddText(
        StackPanel panel,
        string label,
        string key,
        string? hint)
    {
        var box = new TextBox { PlaceholderText = hint ?? "Use global" };
        ToolTip.SetTip(box, $"Override {label} for this game, or leave it empty to use global.");
        AddRow(panel, label, key, box, new TextAccessor(box));
    }

    private void AddRow(
        StackPanel panel,
        string label,
        string key,
        Control editor,
        IRowAccessor accessor)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("200,*"),
            Margin = new Thickness(0, 4, 0, 0),
        };
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(text, 0);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(text);
        grid.Children.Add(editor);
        panel.Children.Add(grid);
        _rows.Add(new OverrideRow(key, accessor));
    }

    private void LoadOverrides()
    {
        GameSettingsOverride? overrides = _settings.GetGameSettingsOverride(_gameId);
        foreach (OverrideRow row in _rows)
        {
            string? value = row.Key switch
            {
                "renderer" => overrides?.Renderer?.ToString(),
                "output" => overrides?.OutputResolution?.ToString(),
                "filter" => overrides?.Filter?.ToString(),
                "aspect" => overrides?.Aspect?.ToString(),
                "vsync" => overrides?.Vsync?.ToString(),
                "audio-device" => overrides?.AudioDevice is null
                    ? null
                    : string.IsNullOrWhiteSpace(overrides.AudioDevice) ? "Default" : overrides.AudioDevice,
                "volume" => overrides?.AudioVolume is null
                    ? null
                    : overrides.AudioVolume.Value.ToString("0.00", CultureInfo.InvariantCulture),
                "input-devices" => overrides is { InputDevices.Count: > 0 }
                    ? string.Join(",", overrides.InputDevices)
                    : null,
                _ => null,
            };
            row.Accessor.Set(value);
        }
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        try
        {
            foreach (OverrideRow row in _rows)
            {
                if (row.Accessor.GetValue() is { } value)
                {
                    GameSettingsOverrides.Set(_settings, _gameId, row.Key, value);
                }
                else
                {
                    GameSettingsOverrides.Clear(_settings, _gameId, row.Key);
                }
            }

            if (!AppSettingsStore.Save(_settings))
            {
                throw new InvalidOperationException("The settings file could not be saved.");
            }

            _changed?.Invoke();
            Close(true);
        }
        catch (Exception exception) when (exception is ArgumentException
            or FormatException
            or InvalidOperationException)
        {
            var dialog = new Window
            {
                Title = "Per-Game Settings",
                Width = 480,
                Height = 180,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBlock
                {
                    Text = exception.Message,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16),
                },
            };
            _ = dialog.ShowDialog(this);
        }
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        GameSettingsOverrides.Clear(_settings, _gameId);
        if (!AppSettingsStore.Save(_settings))
        {
            return;
        }

        _changed?.Invoke();
        Close(true);
    }

    private sealed record OverrideRow(string Key, IRowAccessor Accessor);

    private interface IRowAccessor
    {
        void Set(string? value);

        string? GetValue();
    }

    private sealed class ComboAccessor : IRowAccessor
    {
        private readonly ComboBox _combo;

        public ComboAccessor(ComboBox combo)
        {
            _combo = combo;
            _combo.SelectedIndex = 0;
        }

        public void Set(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                _combo.SelectedIndex = 0;
                return;
            }

            var items = _combo.ItemsSource?.Cast<object>().Select(item => item?.ToString()).ToArray() ?? [];
            int index = Array.FindIndex(
                items,
                item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
            _combo.SelectedIndex = index < 0 ? 0 : index;
        }

        public string? GetValue()
        {
            return _combo.SelectedIndex <= 0
                ? null
                : _combo.SelectedItem as string;
        }
    }

    private sealed class TextAccessor : IRowAccessor
    {
        private readonly TextBox _box;

        public TextAccessor(TextBox box)
        {
            _box = box;
        }

        public void Set(string? text)
        {
            _box.Text = text ?? string.Empty;
        }

        public string? GetValue()
        {
            var text = _box.Text?.Trim() ?? string.Empty;
            return text.Length == 0 ? null : text;
        }
    }
}
