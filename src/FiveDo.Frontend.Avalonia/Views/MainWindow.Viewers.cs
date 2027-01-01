using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Avalonia.Interactivity;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Machine;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Memory viewer and hardware inspector windows plus their snapshot capture requests.
/// </summary>
public partial class MainWindow
{
    private byte[] SnapshotRam()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return [];
        }

        byte[]? snapshot = null;
        void Capture()
        {
            snapshot = RamSearch.Snapshot(machine.Memory.Ram, machine.Memory.RamSize);
        }

        if (_runner is not null && _gameSession.IsRunning)
        {
            _runner.Invoke(Capture);
        }
        else
        {
            Capture();
        }

        return snapshot ?? [];
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnMemoryViewerAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (_machine is null)
        {
            StatusText.Text = "Open a game before opening the memory viewer.";
            return;
        }

        if (_memoryViewerWindow is { } existing)
        {
            existing.Activate();
            return;
        }

        var window = new MemoryViewerWindow(
            GetMemorySnapshot,
            RequestMemorySnapshot,
            AddCheatFromMemoryViewer);
        _memoryViewerWindow = window;
        window.Closed += (_, _) => _memoryViewerWindow = null;
        window.Show(this);
    }

    private void RequestMemorySnapshot()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return;
        }

        if (!_gameSession.IsRunning || _runner is null)
        {
            if (_memorySnapshots.Peek() is { } cached
                && cached.Frame == machine.FramesExecuted)
            {
                return;
            }

            if (_runner is not null)
            {
                try
                {
                    _runner.Invoke(() => CaptureMemorySnapshot(machine));
                }
                catch (InvalidOperationException)
                {
                    // The core is stopping or faulted; the next tick can try again.
                }
            }
            else
            {
                CaptureMemorySnapshot(machine);
            }

            return;
        }

        _memorySnapshots.Request();
    }

    private (MemoryViewerSnapshot? Snapshot, long Version) GetMemorySnapshot()
    {
        return _memorySnapshots.Get();
    }

    private void CaptureMemorySnapshot(FiveDoMachine machine)
    {
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(
            machine.Memory.Ram,
            machine.Memory.Layout,
            machine.FramesExecuted,
            machine.Cpu.ProgramCounter);
        _memorySnapshots.Publish(snapshot);
    }

    private void CaptureRequestedMemorySnapshot()
    {
        if (!_memorySnapshots.ConsumeRequest())
        {
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            CaptureMemorySnapshot(machine);
        }
    }

    private void InvalidateMemorySnapshot()
    {
        _memorySnapshots.Invalidate();
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnHardwareInspector(object? sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_machine is null)
        {
            StatusText.Text = "Open a game before opening the hardware inspector.";
            return;
        }

        if (_hardwareInspectorWindow is { } existing)
        {
            existing.Activate();
            return;
        }

        var callbacks = new HardwareInspectorCallbacks(
            GetHardwareSnapshot,
            RequestHardwareSnapshot,
            () => _machine is null || !_gameSession.IsRunning,
            ToggleHardwarePause,
            AdvanceFrame,
            path => SaveNativeScreenshot(path, ScreenshotFormat.Png),
            () => AsyncEvent.Run(SaveDiagnosticsBundleAsync, "saving a diagnostics bundle"));
        var window = new HardwareInspectorWindow(callbacks);
        _hardwareInspectorWindow = window;
        window.Closed += (_, _) => _hardwareInspectorWindow = null;
        window.Show(this);
    }

    private void ToggleHardwarePause()
    {
        if (_machine is null)
        {
            return;
        }

        if (_gameSession.IsRunning)
        {
            PauseEmulation(showLibrary: false);
        }
        else
        {
            StartEmulation(showGameView: true);
        }
    }

    private void RequestHardwareSnapshot()
    {
        FiveDoMachine? machine = _machine;
        if (machine is null)
        {
            return;
        }

        if (!_gameSession.IsRunning || _runner is null)
        {
            if (_runner is not null)
            {
                try
                {
                    _runner.Invoke(() => CaptureHardwareSnapshot(machine));
                }
                catch (InvalidOperationException)
                {
                    // The core is stopping or faulted; the next tick can try again.
                }
            }
            else
            {
                CaptureHardwareSnapshot(machine);
            }

            return;
        }

        _hardwareSnapshots.Request();
    }

    private (HardwareInspectorSnapshot? Snapshot, long Version) GetHardwareSnapshot()
    {
        return _hardwareSnapshots.Get();
    }

    private void CaptureHardwareSnapshot(FiveDoMachine machine)
    {
        HardwareInspectorSnapshot snapshot = HardwareInspectorSnapshot.Capture(machine);
        _hardwareSnapshots.Publish(snapshot);
    }

    private void CaptureRequestedHardwareSnapshot()
    {
        if (!_hardwareSnapshots.ConsumeRequest())
        {
            return;
        }

        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            CaptureHardwareSnapshot(machine);
        }
    }

    private void InvalidateHardwareSnapshot()
    {
        _hardwareSnapshots.Invalidate();
    }

    private bool AddCheatFromMemoryViewer(CheatEntry entry)
    {
        if (IsRetroAchievementsHardcore)
        {
            StatusText.Text = "Cheats are disabled in RetroAchievements hardcore mode.";
            return false;
        }

        try
        {
            ReloadCheats();
            if (_cheats is null)
            {
                return false;
            }

            var name = entry.Name;
            for (var suffix = 2; _cheats.Find(name) is not null && suffix < 1000; suffix++)
            {
                name = $"{entry.Name} ({suffix})";
            }

            entry.Name = name;
            CheatEntry added = _cheats.Add(entry);
            CheatStore.Save(_cheatPath, CheatDocument.FromSet(_gameId, _cheats));
            ReloadCheats();
            _runner?.ResetRewind();
            StatusText.Text = $"Cheat added: {added.Name} ({added.Code}).";
            ShowOsd($"Cheat added: {added.Name}.", OsdSeverity.Success);
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or FormatException
            or NotSupportedException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Memory-viewer cheat add failed.");
            StatusText.Text = "The cheat could not be added: " + exception.Message;
            return false;
        }
    }
}
