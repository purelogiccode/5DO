using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Edits per-game presentation, input, and emulation overrides.</summary>
public sealed class GameSettingsWindow : Window
{
    private static readonly string[] BooleanValues = ["true", "false"];
    private static readonly string[] UseGlobalValues = ["Use global"];

    private readonly AppSettings _settings;
    private readonly string _gameId;
    private readonly string _gameName;
    private readonly Action? _changed;
    private readonly Dictionary<string, string?> _initialValues = new(StringComparer.Ordinal);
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
        _gameName = gameName;
        _changed = changed;
        Title = "Per-Game Settings";
        Width = 780;
        Height = 760;
        MinWidth = 680;
        MinHeight = 520;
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
            Text = "Choose an override or leave the setting on Use global. Per-game overrides take precedence over global settings, stored game profiles, and automatic recommendations. Changes are saved to this game's per-game JSON configuration file and apply the next time the disc opens.",
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
        });
        var configRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 2, 0, 4),
        };
        configRow.Children.Add(new TextBlock
        {
            Text = AppSettingsStore.GetGameConfigPath(_gameId),
            Opacity = 0.7,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var openConfig = new Button
        {
            Content = "Open config file",
            Margin = new Thickness(8, 0, 0, 0),
        };
        ToolTip.SetTip(openConfig, "Open this game's editable JSON configuration file.");
        openConfig.Click += OnOpenConfigFile;
        Grid.SetColumn(openConfig, 1);
        configRow.Children.Add(openConfig);
        panel.Children.Add(configRow);

        AddCombo(panel, "Renderer", "renderer", Enum.GetNames<VideoRendererKind>());
        AddCombo(panel, "Output resolution", "output", Enum.GetNames<OutputResolution>());
        AddCombo(panel, "Filter", "filter", Enum.GetNames<VideoFilter>());
        AddCombo(panel, "Aspect", "aspect", Enum.GetNames<AspectMode>());
        AddText(panel, "Custom aspect", "custom-aspect", null);
        AddCrop(panel, "Overscan crop (L/T/R/B)", "overscan");
        AddCombo(panel, "VSync (where supported)", "vsync", BooleanValues);
        AddText(panel, "Output device", "audio-device", "Use global / Default");
        AddText(panel, "Volume", "volume", null);
        AddText(
            panel,
            "Input devices",
            "input-devices",
            string.Join(",", _settings.ResolveInputDevices(_gameId)));
        AddText(panel, "Active input devices (0-8)", "active-input-devices", "Automatic");
        AddCombo(panel, "Video region", "region", Enum.GetNames<VideoRegion>());
        AddCombo(panel, "ARM timing", "arm-timing", Enum.GetNames<ArmTimingMode>());
        AddCombo(panel, "CLIO timers", "clio-timers", Enum.GetNames<ClioTimerMode>());
        AddCombo(panel, "CEL timing", "cel-timing", Enum.GetNames<CelTimingMode>());
        AddCombo(panel, "CD timing", "cd-timing", Enum.GetNames<CdromTimingMode>());
        AddCombo(panel, "CD speed", "cd-speed", Enum.GetNames<CdSpeed>());
        AddText(panel, "CPU clock multiplier", "cpu-clock", "Use global (0.5-4.0)");
        AddCombo(panel, "Memory", "memory", Enum.GetNames<MemoryConfiguration>());
        AddCombo(panel, "CPU backend", "cpu-backend", Enum.GetNames<CpuBackendKind>());
        AddText(panel, "Random seed", "random-seed", "Use global / default / 0x...");
        AddText(panel, "Fix mode", "fix-mode", "Automatic or 0x...");
        AddCombo(panel, "High resolution", "high-res", BooleanValues);
        AddCombo(panel, "True 2x CEL", "true-2x", BooleanValues);
        AddCombo(panel, "Deinterlace", "deinterlace", Enum.GetNames<DeinterlaceMode>());
        AddCombo(panel, "Opera DIPIR", "opera-dipir", BooleanValues);
        AddCombo(panel, "Opera soft reset", "opera-soft-reset", BooleanValues);
        AddCombo(panel, "SWI HLE", "swi-hle", BooleanValues);
        AddText(panel, "CD volume (0-1)", "cd-volume", null);
        AddCombo(panel, "Mute CD audio", "cd-mute", BooleanValues);
        AddText(panel, "Run-ahead frames", "run-ahead", null);
        AddText(panel, "Frame delay frames", "frame-delay", null);
        AddCombo(panel, "Adaptive sync (VRR)", "vrr", BooleanValues);
        AddText(
            panel,
            "Audio playback sync (ms)",
            "audio-sync",
            "Use global (negative advances, positive delays)");
        AddCombo(panel, "NVRAM storage", "nvram-storage", Enum.GetNames<NvramStorageMode>());
        AddText(panel, "NVRAM version (0-9)", "nvram-version", null);
        AddText(panel, "BIOS override (MD5)", "bios", "Automatic");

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
        ToolTip.SetTip(reset, "Remove every per-game override; stored game profiles are kept.");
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

    private void AddCrop(
        StackPanel panel,
        string label,
        string key)
    {
        var editor = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
        };
        var boxes = new List<TextBox>(4);
        foreach ((string edge, string tip) in new[]
        {
            ("L", $"Left overscan crop in native pixels (0-{CropInsets.MaxPixels}). Empty fields are treated as 0 when any crop field is set."),
            ("T", $"Top overscan crop in native pixels (0-{CropInsets.MaxPixels}). Empty fields are treated as 0 when any crop field is set."),
            ("R", $"Right overscan crop in native pixels (0-{CropInsets.MaxPixels}). Empty fields are treated as 0 when any crop field is set."),
            ("B", $"Bottom overscan crop in native pixels (0-{CropInsets.MaxPixels}). Empty fields are treated as 0 when any crop field is set."),
        })
        {
            editor.Children.Add(new TextBlock
            {
                Text = edge,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
            });
            var box = new TextBox
            {
                Width = 58,
                PlaceholderText = "0",
            };
            ToolTip.SetTip(box, tip);
            editor.Children.Add(box);
            boxes.Add(box);
        }

        ToolTip.SetTip(
            editor,
            "Per-game overscan crop in native pixels (left, top, right, bottom; 0-32). Leave all four fields empty to use the global or recommended crop.");
        AddRow(panel, label, key, editor, new CropAccessor(boxes[0], boxes[1], boxes[2], boxes[3]));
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
        IReadOnlyList<string>? inputOverride = _settings.GetInputDeviceOverride(_gameId);
        foreach (OverrideRow row in _rows)
        {
            string? value = row.Key switch
            {
                "renderer" => overrides?.Renderer?.ToString(),
                "output" => overrides?.OutputResolution?.ToString(),
                "filter" => (_settings.GetFilterOverride(_gameId) ?? overrides?.Filter)?.ToString(),
                "aspect" => overrides?.Aspect?.ToString(),
                "custom-aspect" => overrides?.CustomAspect is { } customAspect
                    ? customAspect.ToString("0.###", CultureInfo.InvariantCulture)
                    : null,
                "overscan" => overrides?.Overscan is { } crop
                    ? $"{crop.Left},{crop.Top},{crop.Right},{crop.Bottom}"
                    : null,
                "vsync" => overrides?.Vsync is { } vsync ? FormatBool(vsync) : null,
                "audio-device" => overrides?.AudioDevice is null
                    ? null
                    : string.IsNullOrWhiteSpace(overrides.AudioDevice) ? "Default" : overrides.AudioDevice,
                "volume" => overrides?.AudioVolume is null
                    ? null
                    : overrides.AudioVolume.Value.ToString("0.00", CultureInfo.InvariantCulture),
                "input-devices" => inputOverride is { Count: > 0 }
                    ? string.Join(",", inputOverride)
                    : overrides is { InputDevices.Count: > 0 }
                        ? string.Join(",", overrides.InputDevices)
                        : null,
                "active-input-devices" => overrides?.ActiveInputDevices?.ToString(CultureInfo.InvariantCulture),
                "region" => overrides?.Region?.ToString() ?? _settings.GetRegionOverride(_gameId)?.ToString(),
                "arm-timing" => overrides?.ArmTiming?.ToString(),
                "clio-timers" => overrides?.ClioTimers?.ToString(),
                "cel-timing" => overrides?.CelTiming?.ToString(),
                "cd-timing" => overrides?.CdromTiming?.ToString(),
                "cd-speed" => overrides?.CdSpeed?.ToString(),
                "cpu-clock" => overrides?.CpuClockMultiplier is { } clock
                    ? clock.ToString("0.###", CultureInfo.InvariantCulture)
                    : null,
                "memory" => overrides?.MemoryConfiguration?.ToString(),
                "cpu-backend" => overrides?.CpuBackend?.ToString(),
                "random-seed" => overrides is { RandomSeedOverride: true }
                    ? overrides.RandomSeed is { } seed ? $"0x{seed:x8}" : "default"
                    : null,
                "fix-mode" => overrides?.FixMode is { } fixMode
                    ? $"0x{(uint)fixMode:x}"
                    : _settings.GetFixModeOverride(_gameId) is { } legacyFixMode
                        ? $"0x{(uint)legacyFixMode:x}"
                        : null,
                "high-res" => overrides?.HighResolution is { } highResolution
                    ? FormatBool(highResolution)
                    : null,
                "true-2x" => overrides?.TrueHighResolution is { } trueHighResolution
                    ? FormatBool(trueHighResolution)
                    : null,
                "deinterlace" => overrides?.Deinterlace?.ToString(),
                "opera-dipir" => overrides?.OperaDipir is { } operaDipir
                    ? FormatBool(operaDipir)
                    : null,
                "opera-soft-reset" => overrides?.OperaSoftReset is { } operaSoftReset
                    ? FormatBool(operaSoftReset)
                    : null,
                "swi-hle" => overrides?.SwiHle is { } swiHle
                    ? FormatBool(swiHle)
                    : null,
                "cd-volume" => overrides?.CdAudioVolume is { } cdVolume
                    ? cdVolume.ToString("0.00", CultureInfo.InvariantCulture)
                    : null,
                "cd-mute" => overrides?.CdAudioMuted is { } cdMuted
                    ? FormatBool(cdMuted)
                    : null,
                "run-ahead" => overrides?.RunAheadFrames?.ToString(CultureInfo.InvariantCulture),
                "frame-delay" => overrides?.FrameDelayFrames?.ToString(CultureInfo.InvariantCulture),
                "vrr" => overrides?.Vrr is { } vrr ? FormatBool(vrr) : null,
                "audio-sync" => overrides?.AudioSyncMilliseconds?.ToString(CultureInfo.InvariantCulture),
                "nvram-storage" => overrides?.NvramStorageMode?.ToString(),
                "nvram-version" => overrides?.NvramVersion?.ToString(CultureInfo.InvariantCulture),
                "bios" => FormatEditableBiosOverride(
                    overrides?.BiosMd5 ?? _settings.GetBiosOverride(_gameId)),
                _ => null,
            };
            row.Accessor.Set(value);
            _initialValues[row.Key] = value;
        }
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        try
        {
            var pending = new List<(string Key, string? Value)>(_rows.Count);
            foreach (OverrideRow row in _rows)
            {
                string? value = row.Accessor.GetValue();
                _initialValues.TryGetValue(row.Key, out string? initial);
                if (!string.Equals(value, initial, StringComparison.Ordinal))
                {
                    pending.Add((row.Key, value));
                }
            }

            if (pending.Count == 0)
            {
                Close(true);
                return;
            }

            // Validate every entered value before mutating the live settings object so a
            // rejected field cannot leave earlier rows partially applied in memory.
            var validation = new AppSettings();
            foreach ((string key, string? value) in pending)
            {
                if (value is not null)
                {
                    GameSettingsOverrides.Set(validation, _gameId, key, value);
                }
            }

            GameOverrideSnapshot snapshot = CaptureOverrideSnapshot();
            foreach ((string key, string? value) in pending)
            {
                if (value is not null)
                {
                    GameSettingsOverrides.Set(_settings, _gameId, key, value);
                }
                else
                {
                    GameSettingsOverrides.Clear(_settings, _gameId, key);
                }
            }

            if (!SettingsPersistence.Save(_settings))
            {
                RestoreOverrideSnapshot(snapshot);
                throw new InvalidOperationException("The settings file could not be saved.");
            }

            _changed?.Invoke();
            Close(true);
        }
        catch (Exception exception) when (exception is ArgumentException
            or FormatException
            or InvalidOperationException)
        {
            ShowError(exception.Message);
        }
    }

    private GameOverrideSnapshot CaptureOverrideSnapshot()
    {
        return new GameOverrideSnapshot(
            _settings.GetGameSettingsOverride(_gameId)?.Clone(),
            _settings.GetFilterOverride(_gameId),
            _settings.GetFixModeOverride(_gameId),
            _settings.GetBiosOverride(_gameId),
            _settings.GetRegionOverride(_gameId),
            _settings.GetInputDeviceOverride(_gameId)?.ToList(),
            _settings.GetClearedOverrideKeys(_gameId));
    }

    private void RestoreOverrideSnapshot(GameOverrideSnapshot snapshot)
    {
        _settings.SetFilterOverride(_gameId, snapshot.Filter);
        _settings.SetFixModeOverride(_gameId, snapshot.FixMode);
        _settings.SetBiosOverride(_gameId, snapshot.BiosMd5);
        _settings.SetRegionOverride(_gameId, snapshot.Region);
        _settings.SetInputDeviceOverride(_gameId, snapshot.InputDevices);
        _settings.SetGameSettingsOverride(_gameId, snapshot.Override);
        _settings.RestoreClearedOverrideKeys(_gameId, snapshot.ClearedKeys);
    }

    private void OnOpenConfigFile(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        try
        {
            string path = AppSettingsStore.EnsureGameConfigFile(
                _settings,
                _gameId,
                title: _gameName);
            if (!File.Exists(path))
            {
                throw new IOException("The per-game configuration file could not be created.");
            }

            if (!FileLauncher.TryOpen(path, out var error))
            {
                throw new InvalidOperationException(
                    error ?? "The per-game configuration file could not be opened.");
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            ShowError(exception.Message);
        }
    }

    private static string? FormatEditableBiosOverride(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private void ShowError(string message)
    {
        var dialog = new Window
        {
            Title = "Per-Game Settings",
            Width = 480,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
            },
        };
        _ = dialog.ShowDialog(this);
    }

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        GameOverrideSnapshot snapshot = CaptureOverrideSnapshot();
        GameSettingsOverrides.Clear(_settings, _gameId);
        if (!SettingsPersistence.Save(_settings))
        {
            RestoreOverrideSnapshot(snapshot);
            ShowError("The settings file could not be saved.");
            return;
        }

        _changed?.Invoke();
        Close(true);
    }

    private static string FormatBool(bool value) => value ? "true" : "false";

    private sealed record OverrideRow(string Key, IRowAccessor Accessor);

    private sealed record GameOverrideSnapshot(
        GameSettingsOverride? Override,
        VideoFilter? Filter,
        FixMode? FixMode,
        string? BiosMd5,
        VideoRegion? Region,
        IReadOnlyList<string>? InputDevices,
        IReadOnlyList<string> ClearedKeys);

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

    private sealed class CropAccessor : IRowAccessor
    {
        private readonly TextBox[] _boxes;

        public CropAccessor(params TextBox[] boxes)
        {
            _boxes = boxes;
        }

        public void Set(string? value)
        {
            string[] parts = string.IsNullOrWhiteSpace(value)
                ? []
                : value.Split(
                    [',', ';', ' '],
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (var index = 0; index < _boxes.Length; index++)
            {
                _boxes[index].Text = index < parts.Length ? parts[index] : string.Empty;
            }
        }

        public string? GetValue()
        {
            if (!_boxes.Any(box => !string.IsNullOrWhiteSpace(box.Text)))
            {
                return null;
            }

            var edges = new int[_boxes.Length];
            for (var index = 0; index < _boxes.Length; index++)
            {
                var text = _boxes[index].Text?.Trim() ?? string.Empty;
                if (text.Length == 0)
                {
                    edges[index] = 0;
                    continue;
                }

                if (!int.TryParse(
                        text,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out edges[index])
                    || edges[index] < 0
                    || edges[index] > CropInsets.MaxPixels)
                {
                    throw new FormatException(
                        $"Overscan crop values must be integers between 0 and {CropInsets.MaxPixels}.");
                }
            }

            return string.Create(
                CultureInfo.InvariantCulture,
                $"{edges[0]},{edges[1]},{edges[2]},{edges[3]}");
        }
    }
}
