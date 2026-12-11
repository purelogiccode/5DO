using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using FiveDo.Host.Netplay;
using FiveDo.Localization;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>A lightweight in-session netplay chat window.</summary>
internal sealed class NetplayChatWindow : Window
{
    private const int MaxLines = 200;
    private readonly LockstepSession _session;
    private readonly ObservableCollection<string> _lines = [];
    private readonly ListBox _list;
    private readonly TextBox _input;
    private readonly DispatcherTimer _timer;

    /// <summary>Initializes a chat window for a running netplay session.</summary>
    /// <param name="session">Session whose chat queue is polled.</param>
    public NetplayChatWindow(LockstepSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        Title = Localizer.Translate("ui.netplay") + " Chat";
        Width = 440;
        Height = 360;
        MinWidth = 320;
        MinHeight = 240;
        ShowInTaskbar = false;

        _list = new ListBox
        {
            ItemsSource = _lines,
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _input = new TextBox
        {
            PlaceholderText = "Type a message and press Enter",
            MaxLength = 200,
            AcceptsReturn = false,
            Margin = new Thickness(0, 0, 8, 0),
        };
        _input.KeyDown += OnInputKeyDown;
        var send = new Button
        {
            Content = "Send",
            IsDefault = true,
        };
        send.Click += (_, _) => SendCurrent();

        var inputRow = new DockPanel
        {
            LastChildFill = true,
        };
        DockPanel.SetDock(send, Dock.Right);
        inputRow.Children.Add(send);
        inputRow.Children.Add(_input);

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Margin = new Thickness(16),
        };
        Grid.SetRow(_list, 0);
        Grid.SetRow(inputRow, 1);
        grid.Children.Add(_list);
        grid.Children.Add(inputRow);
        Content = grid;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
        Opened += (_, _) => _input.Focus();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendCurrent();
            e.Handled = true;
        }
    }

    private void SendCurrent()
    {
        var text = _input.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            _session.SendChat(text);
            AddLine("You: " + text);
        }
        catch (ObjectDisposedException)
        {
            AddLine("The netplay session has ended.");
        }

        _input.Text = string.Empty;
        _input.Focus();
    }

    private void Poll()
    {
        IReadOnlyList<NetplayChatMessage> messages = _session.TakeChatMessages();
        foreach (NetplayChatMessage message in messages)
        {
            AddLine(
                (message.Player == _session.LocalPlayerIndex ? "You" : "Peer")
                + ": "
                + message.Text);
        }
    }

    private void AddLine(string line)
    {
        _lines.Add(line);
        while (_lines.Count > MaxLines)
        {
            _lines.RemoveAt(0);
        }

        _list.ScrollIntoView(_lines[^1]);
    }
}
