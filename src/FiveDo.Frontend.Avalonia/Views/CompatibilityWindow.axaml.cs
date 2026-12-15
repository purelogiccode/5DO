using System;
using System.Diagnostics;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FiveDo.Core;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Shows the embedded compatibility grade, notes, known issues, and recommended
/// per-game settings, and applies the recommendations without replacing explicit
/// user overrides.
/// </summary>
public partial class CompatibilityWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CompatibilityRecommendation _recommendation;
    private readonly string _gameId;
    private bool _applied;

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public CompatibilityWindow()
        : this(
            new CompatibilityInfo(
                "preview",
                "Compatibility preview",
                "Playable",
                "rendered",
                "No notes.",
                "None recorded.",
                "Automatic (region matching)",
                null,
                null,
                [],
                null,
                string.Empty),
            CompatibilityRecommendation.Create(
                new CompatibilityInfo(
                    "preview",
                    "Compatibility preview",
                    "Playable",
                    "rendered",
                    "No notes.",
                    "None recorded.",
                    "Automatic (region matching)",
                    null,
                    null,
                    [],
                    null,
                    string.Empty),
                null),
            new AppSettings(),
            string.Empty)
    {
    }

    /// <summary>Creates the compatibility panel.</summary>
    /// <param name="info">Compatibility data for the current game.</param>
    /// <param name="recommendation">Recommendation and fix mode.</param>
    /// <param name="settings">Settings that receive the per-game overrides.</param>
    /// <param name="gameId">4DO game ID, or an empty string when unknown.</param>
    public CompatibilityWindow(
        CompatibilityInfo info,
        CompatibilityRecommendation recommendation,
        AppSettings settings,
        string gameId)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(recommendation);
        ArgumentNullException.ThrowIfNull(settings);
        InitializeComponent();
        _settings = settings;
        _recommendation = recommendation;
        _gameId = gameId;
        Title = $"Compatibility - {info.Title}";
        TitleText.Text = info.Title;
        SubtitleText.Text =
            $"Data updated {info.SourceUpdated}; sweep status {info.Status}; grade {info.Grade}.";
        RecommendedText.Text =
            $"Recommended BIOS: {info.RecommendedBios}\n"
            + $"Region: {FormatRegion(info.RecommendedRegion)}\n"
            + $"Input: {FormatInput(info.RecommendedInputDevices)}\n"
            + $"ARM timing: {FormatArmTiming(recommendation.RecommendedArmTiming)}\n"
            + $"CEL timing: {FormatCelTiming(recommendation.RecommendedCelTiming)}\n"
            + $"Overscan crop: {FormatOverscan(recommendation.RecommendedOverscan)}\n"
            + $"Fix mode: {FormatFixMode(recommendation.RecommendedFixMode)}";
        NotesText.Text = $"Playability notes:\n{info.Notes}";
        KnownIssuesText.Text = $"Known issues:\n{info.KnownIssues}";
        ApplyHintText.Text = string.IsNullOrWhiteSpace(gameId)
            ? "Start a recognized game to apply per-game recommendations."
            : "Apply writes per-game overrides. Explicit region, BIOS, input, fix, timing, or crop overrides are kept.";
        ApplyButton.IsEnabled = !string.IsNullOrWhiteSpace(gameId);
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameId))
        {
            StatusText.Text = "A recognized game is required before settings can be applied.";
            return;
        }

        CompatibilityApplyResult result = _recommendation.Apply(_settings, _gameId);
        StatusText.Text = result.Summary;
        _applied = result.AnyApplied;
        ApplyButton.IsEnabled = false;
    }

    private void OnOpenDocs(object? sender, RoutedEventArgs e)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(
                "https://github.com/purelogiccode/5DO/blob/master/docs/Compatibility.md")
            {
                UseShellExecute = true,
            });
            if (process is null)
            {
                StatusText.Text = "The documentation could not be opened.";
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            StatusText.Text = $"The documentation could not be opened: {exception.Message}";
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(_applied);

    private static string FormatRegion(VideoRegion? region)
    {
        return region switch
        {
            VideoRegion.Ntsc => "NTSC (default)",
            VideoRegion.Pal1 => "PAL1 (320x288, 50 Hz)",
            VideoRegion.Pal2 => "PAL2 (384x288, 50 Hz)",
            _ => "Automatic",
        };
    }

    private static string FormatInput(System.Collections.Generic.IReadOnlyList<string> devices)
    {
        if (devices.Count == 0)
        {
            return "Joypad (default)";
        }

        return string.Join(
            ", ",
            devices.Select((device, index) => $"{index + 1}: {device}"));
    }

    private static string FormatArmTiming(ArmTimingMode? mode)
    {
        return mode is null ? "Default (FreeDO-compatible)" : mode.ToString()!;
    }

    private static string FormatCelTiming(CelTimingMode? mode)
    {
        return mode is null ? "Default (FreeDO-compatible)" : mode.ToString()!;
    }

    private static string FormatOverscan(CropInsets? crop)
    {
        return crop is { } insets && !insets.IsEmpty
            ? $"L{insets.Left} T{insets.Top} R{insets.Right} B{insets.Bottom} (native pixels)"
            : "None";
    }

    private static string FormatFixMode(FixMode? mode)
    {
        return mode is null ? "None / automatic" : $"0x{(uint)mode.Value:x8}";
    }
}
