using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FiveDo.Host;
using FiveDo.Localization;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Callbacks supplied by the shell for the live read-only hardware inspector.</summary>
/// <param name="SnapshotSource">Returns the latest snapshot and its version.</param>
/// <param name="RequestSnapshot">Requests a fresh snapshot on the emulation thread.</param>
/// <param name="IsPaused">Returns whether emulation is paused.</param>
/// <param name="TogglePause">Pauses or resumes emulation.</param>
/// <param name="StepFrame">Advances exactly one frame.</param>
/// <param name="SaveFramePng">Writes the current frame as a PNG.</param>
/// <param name="SaveDiagnostics">Opens the diagnostics-bundle save flow.</param>
public sealed record HardwareInspectorCallbacks(
    Func<(HardwareInspectorSnapshot? Snapshot, long Version)> SnapshotSource,
    Action RequestSnapshot,
    Func<bool> IsPaused,
    Action TogglePause,
    Action StepFrame,
    Func<string, bool> SaveFramePng,
    Action SaveDiagnostics);

/// <summary>
/// Read-only live inspector for ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and the memory map.
/// </summary>
/// <remarks>
/// The shell supplies a non-blocking snapshot source. The window never touches the live
/// machine, never writes registers or memory, and adds no breakpoints. It can request a
/// snapshot, pause/resume, step one frame, save JSON plus a frame PNG, and attach the
/// snapshot to a privacy-scrubbed diagnostics bundle.
/// </remarks>
public partial class HardwareInspectorWindow : Window
{
    private readonly HardwareInspectorCallbacks? _callbacks;
    private readonly DispatcherTimer? _refreshTimer;
    private HardwareInspectorSnapshot? _snapshot;
    private long _snapshotVersion;

    /// <summary>Creates an empty inspector for XAML preview and smoke tests.</summary>
    public HardwareInspectorWindow()
        : this(null)
    {
    }

    /// <summary>Creates the inspector.</summary>
    /// <param name="callbacks">Shell callbacks, or <see langword="null"/> for a static preview.</param>
    public HardwareInspectorWindow(HardwareInspectorCallbacks? callbacks)
    {
        InitializeComponent();
        _callbacks = callbacks;
        if (callbacks is null)
        {
            HintText.Text = "Open a 3DO game before inspecting hardware.";
            StatusText.Text = "No machine.";
            return;
        }

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _refreshTimer.Tick += (_, _) =>
        {
            if (AutoRefreshCheck.IsChecked == true)
            {
                PollSnapshot();
            }
        };
        _refreshTimer.Start();
        Closed += (_, _) => _refreshTimer.Stop();
        callbacks.RequestSnapshot();
        PollSnapshot();
    }

    private void PollSnapshot()
    {
        if (_callbacks is null)
        {
            return;
        }

        (HardwareInspectorSnapshot? snapshot, long version) = _callbacks.SnapshotSource();
        UpdatePauseButton();
        if (snapshot is null || version == _snapshotVersion)
        {
            return;
        }

        _snapshot = snapshot;
        _snapshotVersion = version;
        Render(snapshot);
    }

    private void Render(HardwareInspectorSnapshot snapshot)
    {
        ArmText.Text = HardwareInspectorText.Arm(snapshot.Arm);
        ClioText.Text = HardwareInspectorText.Clio(snapshot.Clio);
        MadamText.Text = HardwareInspectorText.Madam(snapshot.Madam);
        SportText.Text = HardwareInspectorText.Sport(snapshot.Sport);
        DspText.Text = HardwareInspectorText.Dsp(snapshot.Dsp);
        CdromText.Text = HardwareInspectorText.Cdrom(snapshot.Cdrom);
        MemoryText.Text = HardwareInspectorText.Memory(snapshot.Memory);
        StatusText.Text =
            $"frame {snapshot.Frame:N0} | PC 0x{snapshot.Arm.ProgramCounter:X8} | "
            + $"{snapshot.Arm.Mode} | CEL {snapshot.Madam.Fsm}";
    }

    private void UpdatePauseButton()
    {
        PauseButton.IsEnabled = _callbacks is not null;
        PauseButton.Content = _callbacks?.IsPaused() == true
            ? Localizer.Translate("ui.resume")
            : Localizer.Translate("ui.pause");
    }

    private void OnPause(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _callbacks?.TogglePause();
        _callbacks?.RequestSnapshot();
        PollSnapshot();
    }

    private void OnStep(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _callbacks?.StepFrame();
        _callbacks?.RequestSnapshot();
        PollSnapshot();
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _callbacks?.RequestSnapshot();
        PollSnapshot();
    }

    private void OnCopy(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_snapshot is null)
        {
            HintText.Text = "No hardware snapshot yet.";
            return;
        }

        AsyncEvent.Run(CopyReportAsync, "copying the hardware snapshot");
    }

    private async Task CopyReportAsync()
    {
        if (Clipboard is null || _snapshot is null)
        {
            HintText.Text = "The clipboard is not available.";
            return;
        }

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(_snapshot.ToText()));
        await Clipboard.SetDataAsync(transfer).ConfigureAwait(true);
        HintText.Text = "Copied the hardware report.";
    }

    private void OnSaveSnapshot(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        AsyncEvent.Run(SaveSnapshotAsync, "saving a hardware snapshot");
    }

    private async Task SaveSnapshotAsync()
    {
        if (_snapshot is null)
        {
            HintText.Text = "No hardware snapshot yet.";
            return;
        }

        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save hardware snapshot",
            SuggestedFileName = $"hardware-frame-{_snapshot.Frame}.json",
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("Hardware snapshot") { Patterns = ["*.json"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                path += ".json";
            }

            File.WriteAllText(
                path,
                _snapshot.ToJson(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var framePath = Path.ChangeExtension(path, ".png");
            var frameSaved = _callbacks?.SaveFramePng(framePath) == true;
            HintText.Text = frameSaved
                ? $"Saved {Path.GetFileName(path)} and {Path.GetFileName(framePath)}."
                : $"Saved {Path.GetFileName(path)}. The frame PNG was not available.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            HintText.Text = $"Could not save the hardware snapshot: {exception.Message}";
        }
    }

    private void OnDiagnostics(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_callbacks is null)
        {
            HintText.Text = "No machine is available.";
            return;
        }

        _callbacks.SaveDiagnostics();
        HintText.Text = "Choose where to save the bundle; hardware.json is included.";
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        Close();
    }
}
