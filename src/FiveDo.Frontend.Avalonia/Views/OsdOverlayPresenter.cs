using System;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Threading;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host.Osd;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Owns the on-screen-display queue, observable row collection, expiry timer, and
/// <see cref="ListBox"/> binding for the desktop shell.
/// </summary>
internal sealed class OsdOverlayPresenter
{
    private readonly ItemsControl _list;
    private readonly Func<bool> _enabled;
    private readonly OsdNotifications _notifications = new();
    private readonly ObservableCollection<OsdEntry> _entries = [];
    private DispatcherTimer? _timer;

    /// <summary>Initializes the OSD overlay for a list control.</summary>
    /// <param name="list">List control bound to the OSD rows.</param>
    /// <param name="enabled">Whether OSD messages are currently enabled.</param>
    /// <param name="lifetime">Initial message lifetime.</param>
    public OsdOverlayPresenter(ItemsControl list, Func<bool> enabled, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(enabled);
        _list = list;
        _enabled = enabled;
        _notifications.Lifetime = lifetime;
        _list.ItemsSource = _entries;
    }

    /// <summary>Gets or sets the lifetime applied to new OSD messages.</summary>
    public TimeSpan Lifetime
    {
        get => _notifications.Lifetime;
        set => _notifications.Lifetime = value;
    }

    /// <summary>Applies duration changes and clears queued messages when disabled.</summary>
    /// <param name="lifetime">New message lifetime.</param>
    /// <param name="enabled">Whether OSD messages are enabled.</param>
    public void ApplySettings(TimeSpan lifetime, bool enabled)
    {
        _notifications.Lifetime = lifetime;
        if (!enabled)
        {
            _notifications.Clear();
            SyncEntries();
            _timer?.Stop();
        }
    }

    /// <summary>Enqueues an OSD message and starts the expiry timer when needed.</summary>
    /// <param name="text">Message text.</param>
    /// <param name="severity">Message severity.</param>
    /// <param name="badgeUrl">Optional achievement badge URL.</param>
    /// <returns><see langword="true"/> when the message was accepted for display.</returns>
    public bool Show(string text, OsdSeverity severity = OsdSeverity.Info, string? badgeUrl = null)
    {
        if (!_enabled() || _notifications.Enqueue(text, severity, DateTimeOffset.UtcNow, badgeUrl) is null)
        {
            return false;
        }

        SyncEntries();
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += (_, _) =>
            {
                if (_notifications.RemoveExpired(DateTimeOffset.UtcNow) > 0)
                {
                    SyncEntries();
                }

                if (_notifications.Count == 0)
                {
                    _timer?.Stop();
                }
            };
        }

        _timer.Start();
        return true;
    }

    private void SyncEntries()
    {
        _entries.Clear();
        foreach (OsdMessage message in _notifications.Messages)
        {
            _entries.Add(new OsdEntry(message.Text, message.Severity, message.BadgeUrl));
        }
    }
}
