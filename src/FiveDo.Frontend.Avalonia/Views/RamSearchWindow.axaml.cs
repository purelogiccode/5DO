using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FiveDo.Cheats;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Scans guest RAM for a value and turns a candidate into a normal cheat entry.
/// </summary>
public partial class RamSearchWindow : Window
{
    private readonly Func<byte[]> _snapshot;
    private RamSearch _search = new();
    private IReadOnlyList<RamSearchRow> _rows = [];

    /// <summary>Creates an empty window for XAML preview and smoke tests.</summary>
    public RamSearchWindow()
        : this(() => [])
    {
    }

    /// <summary>Creates a RAM search over a snapshot provider.</summary>
    /// <param name="snapshot">Returns a fresh CPU-visible RAM snapshot.</param>
    public RamSearchWindow(Func<byte[]> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        InitializeComponent();
        SizeCombo.ItemsSource = new[] { "8-bit", "16-bit", "32-bit" };
        SizeCombo.SelectedIndex = 2;
        CompareCombo.ItemsSource = Enum.GetValues<RamSearchComparison>();
        CompareCombo.SelectedItem = RamSearchComparison.Equal;
        UpdateStatus();
    }

    private RamSearchSize SelectedSize => SizeCombo.SelectedIndex switch
    {
        0 => RamSearchSize.Byte,
        1 => RamSearchSize.Word,
        _ => RamSearchSize.Dword,
    };

    private static bool IsRelativeComparison(RamSearchComparison comparison)
    {
        return comparison is RamSearchComparison.Changed
            or RamSearchComparison.Unchanged
            or RamSearchComparison.Increased
            or RamSearchComparison.Decreased;
    }

    private void OnFirstScan(object? sender, RoutedEventArgs e)
    {
        if (!TryReadValue(out uint value))
        {
            return;
        }

        byte[] snapshot = _snapshot();
        if (snapshot.Length == 0)
        {
            StatusText.Text = "RAM is not available. Start a game first.";
            return;
        }

        _search = new RamSearch(SelectedSize, (int)SelectedSize);
        _search.FirstScan(snapshot, value);
        RefreshRows();
    }

    private void OnNextScan(object? sender, RoutedEventArgs e)
    {
        if (_search.Results.Count == 0)
        {
            StatusText.Text = "Run a first scan before filtering.";
            return;
        }

        var comparison = CompareCombo.SelectedItem is RamSearchComparison selected
            ? selected
            : RamSearchComparison.Equal;
        uint value = 0;
        if (!IsRelativeComparison(comparison) && !TryReadValue(out value))
        {
            return;
        }

        byte[] snapshot = _snapshot();
        if (snapshot.Length == 0)
        {
            StatusText.Text = "RAM is not available. Start a game first.";
            return;
        }

        try
        {
            _search.NextScan(snapshot, comparison, value);
        }
        catch (InvalidOperationException exception)
        {
            StatusText.Text = exception.Message;
            return;
        }

        RefreshRows();
    }

    private void OnClear(object? sender, RoutedEventArgs e)
    {
        _search.Clear();
        _rows = [];
        ResultList.ItemsSource = _rows;
        AddButton.IsEnabled = false;
        FreezeButton.IsEnabled = false;
        StatusText.Text = "Cleared the RAM-search candidates.";
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        bool hasSelection = ResultList.SelectedItem is RamSearchRow;
        AddButton.IsEnabled = hasSelection;
        FreezeButton.IsEnabled = hasSelection;
    }

    private void OnCopyCode(object? sender, RoutedEventArgs e)
    {
        if (ResultList.SelectedItem is not RamSearchRow row)
        {
            StatusText.Text = "Select a candidate first.";
            return;
        }

        AsyncEvent.Run(async () =>
        {
            if (Clipboard is null)
            {
                StatusText.Text = "The clipboard is not available.";
                return;
            }

            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateText(row.Code));
            await Clipboard.SetDataAsync(transfer).ConfigureAwait(true);
            StatusText.Text = $"Copied {row.Code}.";
        }, "copying a RAM-search code");
    }

    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        ReturnEntry(enabled: false);
    }

    private void OnFreeze(object? sender, RoutedEventArgs e)
    {
        ReturnEntry(enabled: true);
    }

    private void ReturnEntry(bool enabled)
    {
        if (ResultList.SelectedItem is not RamSearchRow row)
        {
            StatusText.Text = "Select a candidate first.";
            return;
        }

        var entry = new CheatEntry
        {
            Name = $"RAM {row.Result.Address:x8} = {row.Result.Value:x}",
            Description = $"RAM search at {row.AddressText} (previous value {row.ValueText}).",
            Code = row.Code,
            Enabled = enabled,
        };
        Close(entry);
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);

    private bool TryReadValue(out uint value)
    {
        var text = ValueBox.Text?.Trim() ?? "0";
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (uint.TryParse(
                    text[2..],
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out value))
            {
                return true;
            }
        }
        else if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = 0;
        StatusText.Text = "Enter a decimal or 0x-prefixed value.";
        return false;
    }

    private void RefreshRows()
    {
        _rows = _search.Results
            .Take(1000)
            .Select(result => new RamSearchRow(
                result,
                $"0x{result.Address:x8}",
                $"0x{result.Value:x8}",
                RamSearch.WriteCode(result, _search.Size)))
            .ToArray();
        ResultList.ItemsSource = _rows;
        AddButton.IsEnabled = false;
        FreezeButton.IsEnabled = false;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        int count = _search.Results.Count;
        CountText.Text = $"{count:N0} candidate(s)";
        StatusText.Text = _search.Truncated
            ? $"Showing the first 1,000 of {count:N0} candidates; narrow the scan for a complete list."
            : $"{count:N0} candidate(s). Select one to add or freeze it.";
    }
}

/// <summary>One RAM-search row shown in the candidate list.</summary>
/// <param name="Result">Address and previous value.</param>
/// <param name="AddressText">Formatted address.</param>
/// <param name="ValueText">Formatted value.</param>
/// <param name="Code">Generated cheat write code.</param>
public sealed record RamSearchRow(
    RamSearchResult Result,
    string AddressText,
    string ValueText,
    string Code);
