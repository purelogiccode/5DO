using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Read-only DRAM/VRAM viewer with paging, follow-PC, search, copy, and freeze-as-cheat.
/// </summary>
/// <remarks>
/// The owner supplies a non-blocking snapshot source. The source is polled on a timer;
/// the window never touches the live machine and never pauses emulation on its own.
/// </remarks>
public partial class MemoryViewerWindow : Window
{
    private const int VisibleRows = 20;
    private const int BytesPerRow = MemoryViewerSnapshot.DefaultBytesPerRow;

    private readonly Func<(MemoryViewerSnapshot? Snapshot, long Version)>? _snapshotSource;
    private readonly Action? _requestSnapshot;
    private readonly Func<CheatEntry, bool>? _addCheat;
    private readonly DispatcherTimer? _refreshTimer;

    private MemoryViewerSnapshot? _snapshot;
    private long _snapshotVersion;
    private MemoryRegion _region = MemoryRegion.Dram;
    private uint _address;
    private IReadOnlyList<MemorySearchMatch> _matches = [];
    private bool _initialized;

    /// <summary>Creates an empty viewer for XAML preview and smoke tests.</summary>
    public MemoryViewerWindow()
        : this(null, null, null)
    {
    }

    /// <summary>Creates the memory viewer.</summary>
    /// <param name="snapshotSource">Returns the latest snapshot and its version.</param>
    /// <param name="requestSnapshot">Requests a new snapshot on the emulation thread.</param>
    /// <param name="addCheat">Adds a cheat entry and returns whether it was accepted.</param>
    public MemoryViewerWindow(
        Func<(MemoryViewerSnapshot? Snapshot, long Version)>? snapshotSource,
        Action? requestSnapshot,
        Func<CheatEntry, bool>? addCheat)
    {
        InitializeComponent();
        _snapshotSource = snapshotSource;
        _requestSnapshot = requestSnapshot;
        _addCheat = addCheat;
        _initialized = true;
        RegionCombo.SelectedIndex = 0;
        SearchKindCombo.SelectedIndex = 0;
        FreezeWidthCombo.SelectedIndex = 2;
        AddressBox.Text = "0x00000000";
        UpdateHeader();

        if (_snapshotSource is null)
        {
            StatusText.Text = "Open a game before inspecting memory.";
            return;
        }

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _refreshTimer.Tick += (_, _) => PollSnapshot();
        _refreshTimer.Start();
        _requestSnapshot?.Invoke();
        Closed += (_, _) => _refreshTimer.Stop();
    }

    private void PollSnapshot()
    {
        _requestSnapshot?.Invoke();
        if (_snapshotSource is null)
        {
            return;
        }

        (MemoryViewerSnapshot? snapshot, long version) = _snapshotSource();
        if (snapshot is null || version == _snapshotVersion)
        {
            return;
        }

        _snapshot = snapshot;
        _snapshotVersion = version;
        if (FollowPcCheck.IsChecked == true)
        {
            FollowProgramCounter(snapshot);
        }

        Render();
    }

    private void FollowProgramCounter(MemoryViewerSnapshot snapshot)
    {
        uint pc = snapshot.ProgramCounter;
        if (pc < (uint)snapshot.DramSize)
        {
            if (_region != MemoryRegion.Dram)
            {
                RegionCombo.SelectedIndex = 0;
            }

            SetAddress(pc);
            return;
        }

        if (pc >= (uint)snapshot.Layout.VramBase
            && pc < (uint)(snapshot.Layout.VramBase + snapshot.VramSize))
        {
            if (_region != MemoryRegion.Vram)
            {
                RegionCombo.SelectedIndex = 1;
            }

            SetAddress(pc - (uint)snapshot.Layout.VramBase);
            return;
        }

        if (_region == MemoryRegion.All && pc < (uint)snapshot.Size)
        {
            SetAddress(pc);
        }
    }

    private void OnRegionChanged(object? sender, SelectionChangedEventArgs e)
    {
        int index = (sender as ComboBox)?.SelectedIndex ?? -1;
        _region = index switch
        {
            1 => MemoryRegion.Vram,
            2 => MemoryRegion.All,
            _ => MemoryRegion.Dram,
        };
        if (!_initialized)
        {
            return;
        }

        _address = 0;
        Render();
    }

    private void OnGo(object? sender, RoutedEventArgs e)
    {
        NavigateFromAddressBox();
    }

    private void OnAddressKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        NavigateFromAddressBox();
        e.Handled = true;
    }

    private void NavigateFromAddressBox()
    {
        var text = AddressBox.Text?.Trim() ?? string.Empty;
        if (TryParseAddress(text, out uint address, out MemoryRegion? region))
        {
            if (region is not null)
            {
                RegionCombo.SelectedIndex = region.Value switch
                {
                    MemoryRegion.Vram => 1,
                    MemoryRegion.All => 2,
                    _ => 0,
                };
            }

            SetAddress(address);
            return;
        }

        StatusText.Text = "Enter a decimal or 0x-prefixed address (optionally prefixed with dram:, vram:, or ram:).";
    }

    private static bool TryParseAddress(string text, out uint address, out MemoryRegion? region)
    {
        region = null;
        var value = text.Trim();
        if (value.StartsWith("dram:", StringComparison.OrdinalIgnoreCase))
        {
            region = MemoryRegion.Dram;
            value = value[5..].Trim();
        }
        else if (value.StartsWith("vram:", StringComparison.OrdinalIgnoreCase))
        {
            region = MemoryRegion.Vram;
            value = value[5..].Trim();
        }
        else if (value.StartsWith("ram:", StringComparison.OrdinalIgnoreCase))
        {
            region = MemoryRegion.All;
            value = value[4..].Trim();
        }

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return uint.TryParse(
                value[2..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out address);
        }

        if (value.StartsWith('$'))
        {
            return uint.TryParse(
                value[1..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out address);
        }

        if (uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out address))
        {
            return true;
        }

        return uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
    }

    private void SetAddress(uint address)
    {
        if (_snapshot is null)
        {
            _address = address;
            AddressBox.Text = $"0x{address:X8}";
            return;
        }

        MemoryRegionInfo info = _snapshot.GetRegion(_region);
        _address = Math.Min(address, (uint)Math.Max(info.Length - 1, 0));
        AddressBox.Text = $"0x{_address:X8}";
        Render();
    }

    private void OnPageUp(object? sender, RoutedEventArgs e)
    {
        if (_snapshot is null)
        {
            return;
        }

        uint page = (uint)(VisibleRows * BytesPerRow);
        SetAddress(_address > page ? _address - page : 0);
    }

    private void OnPageDown(object? sender, RoutedEventArgs e)
    {
        if (_snapshot is null)
        {
            return;
        }

        MemoryRegionInfo info = _snapshot.GetRegion(_region);
        uint page = (uint)(VisibleRows * BytesPerRow);
        uint lastStart = info.Length > page ? (uint)(info.Length - (int)page) : 0;
        SetAddress(Math.Min(lastStart, _address + page));
    }

    private void OnFollowPcChanged(object? sender, RoutedEventArgs e)
    {
        if (FollowPcCheck.IsChecked == true && _snapshot is not null)
        {
            FollowProgramCounter(_snapshot);
        }
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        _requestSnapshot?.Invoke();
        StatusText.Text = "Snapshot requested.";
    }

    private void Render()
    {
        if (_snapshot is null)
        {
            DumpText.Text = string.Empty;
            UpdateHeader();
            return;
        }

        MemoryRegionInfo info = _snapshot.GetRegion(_region);
        _address = Math.Min(_address, (uint)Math.Max(info.Length - 1, 0));
        AddressBox.Text = $"0x{_address:X8}";
        DumpText.Text = _snapshot.FormatDump(_region, _address, VisibleRows, BytesPerRow);
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        if (_snapshot is null)
        {
            HeaderText.Text = "No memory snapshot yet.";
            return;
        }

        MemoryRegionInfo info = _snapshot.GetRegion(_region);
        uint end = (uint)Math.Max(0, info.Length - 1);
        HeaderText.Text =
            $"{info.Label} 0x{_address:X8}-0x{end:X8}  "
            + $"{MemoryLayout.FormatDescription(_snapshot.Layout.Configuration)}  "
            + $"frame {_snapshot.Frame:N0}  PC 0x{_snapshot.ProgramCounter:X8}";
    }

    private MemorySearchKind SelectedSearchKind => SearchKindCombo.SelectedIndex switch
    {
        1 => MemorySearchKind.Hex,
        2 => MemorySearchKind.Byte,
        3 => MemorySearchKind.Word,
        _ => MemorySearchKind.Text,
    };

    private int SelectedWidth => FreezeWidthCombo.SelectedIndex switch
    {
        0 => 1,
        1 => 2,
        _ => 4,
    };

    private void OnSearch(object? sender, RoutedEventArgs e)
    {
        if (_snapshot is null)
        {
            StatusText.Text = "No memory snapshot yet.";
            return;
        }

        try
        {
            MemorySearchKind kind = SelectedSearchKind;
            _matches = MemoryViewerSearch.Find(
                _snapshot,
                _region,
                kind,
                SearchValueBox.Text ?? string.Empty,
                kind == MemorySearchKind.Text && IgnoreCaseCheck.IsChecked == true);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            StatusText.Text = exception.Message;
            return;
        }

        var rows = _matches
            .Take(MemoryViewerSearch.DefaultLimit)
            .Select(match => new MemorySearchRow(
                match,
                FormatRegion(match.Region),
                $"0x{match.Address:X8}",
                match.Preview))
            .ToArray();
        SearchResults.ItemsSource = rows;
        StatusText.Text = rows.Length == 0
            ? "No matches."
            : rows.Length < _matches.Count
                ? $"Showing the first {rows.Length:N0} of {_matches.Count:N0} matches. Double-click one to jump to it."
                : $"{rows.Length:N0} match(es). Double-click one to jump to it.";
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        OnSearch(sender, e);
        e.Handled = true;
    }

    private void OnClearSearch(object? sender, RoutedEventArgs e)
    {
        _matches = [];
        SearchResults.ItemsSource = null;
        StatusText.Text = "Search cleared.";
    }

    private void OnSearchResultActivated(object? sender, TappedEventArgs e)
    {
        if (SearchResults.SelectedItem is not MemorySearchRow row)
        {
            return;
        }

        RegionCombo.SelectedIndex = row.Match.Region switch
        {
            MemoryRegion.Vram => 1,
            MemoryRegion.Dram => 0,
            _ => 2,
        };
        SetAddress(row.Match.Address);
        e.Handled = true;
    }

    private void OnAddCheat(object? sender, RoutedEventArgs e)
    {
        AddCheat(enabled: false);
    }

    private void OnFreezeValue(object? sender, RoutedEventArgs e)
    {
        AddCheat(enabled: true);
    }

    private void AddCheat(bool enabled)
    {
        if (_snapshot is null)
        {
            StatusText.Text = "No memory snapshot yet.";
            return;
        }

        MemoryRegionInfo info = _snapshot.GetRegion(_region);
        if (!_snapshot.TryGetOffset(_region, _address, out _))
        {
            StatusText.Text = "The current address is outside the region.";
            return;
        }

        int width = SelectedWidth;
        uint value = _snapshot.ReadValue(_region, _address, width);
        uint absolute = _snapshot.ToAbsoluteAddress(_region, _address);
        string code = width switch
        {
            1 => $"write8 0x{absolute:X8} = 0x{value:X2}",
            2 => $"write16 0x{absolute:X8} = 0x{value:X4}",
            _ => $"write32 0x{absolute:X8} = 0x{value:X8}",
        };
        var entry = new CheatEntry
        {
            Name = $"{info.Label} 0x{_address:X8} = 0x{value:X}",
            Description =
                $"Memory viewer at {info.Label} 0x{_address:X8} "
                + $"(absolute 0x{absolute:X8}, frame {_snapshot.Frame:N0}).",
            Code = code,
            Enabled = enabled,
        };
        if (_addCheat?.Invoke(entry) == true)
        {
            StatusText.Text = enabled
                ? $"Frozen {entry.Code}."
                : $"Added {entry.Code}.";
        }
        else
        {
            StatusText.Text = "The cheat was not added (hardcore mode, duplicate name, or invalid code).";
        }
    }

    private void OnCopyDump(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(CopyDumpAsync, "copying the memory dump");
    }

    private async System.Threading.Tasks.Task CopyDumpAsync()
    {
        if (Clipboard is null)
        {
            StatusText.Text = "The clipboard is not available.";
            return;
        }

        var text = HeaderText.Text + Environment.NewLine + DumpText.Text;
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(text));
        await Clipboard.SetDataAsync(transfer).ConfigureAwait(true);
        StatusText.Text = "Copied the visible memory dump.";
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private static string FormatRegion(MemoryRegion region)
    {
        return region switch
        {
            MemoryRegion.Dram => "DRAM",
            MemoryRegion.Vram => "VRAM",
            _ => "RAM",
        };
    }
}

/// <summary>One memory-search row shown in the viewer.</summary>
/// <param name="Match">The underlying match.</param>
/// <param name="RegionText">Short region label.</param>
/// <param name="AddressText">Formatted region-relative address.</param>
/// <param name="Preview">Printable preview.</param>
public sealed record MemorySearchRow(
    MemorySearchMatch Match,
    string RegionText,
    string AddressText,
    string Preview);
