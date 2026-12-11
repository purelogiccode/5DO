using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// A modeless in-session chat window. The emulator keeps running while the player types;
/// messages travel over the netplay datagram channel so direct and lobby sessions both work.
/// </summary>
internal sealed class NetplayChatWindow : Window
{
    private const int MaximumLogLines = 200;

    private readonly Func<string, bool> _send;
    private readonly StackPanel _log;
    private readonly ScrollViewer _scroll;
    private readonly TextBox _input;
    private readonly Button _sendButton;
    private readonly TextBlock _status;

    public NetplayChatWindow(Func<string, bool> send)
    {
        ArgumentNullException.ThrowIfNull(send);
        _send = send;
        Title = "Netplay Chat";
        Width = 460;
        Height = 340;
        MinWidth = 320;
        MinHeight = 220;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _log = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
        };
        _scroll = new ScrollViewer
        {
            Content = _log,
        };

        _input = new TextBox
        {
            PlaceholderText = "Type a message and press Enter",
            AcceptsReturn = false,
            MaxLength = 200,
        };
        _input.KeyDown += OnInputKeyDown;
        _sendButton = new Button
        {
            Content = "Send",
            Margin = new Thickness(8, 0, 0, 0),
        };
        _sendButton.Click += (_, _) => SendInput();
        var composer = new DockPanel
        {
            Margin = new Thickness(12, 0, 12, 0),
        };
        DockPanel.SetDock(_sendButton, Dock.Right);
        composer.Children.Add(_sendButton);
        composer.Children.Add(_input);

        _status = new TextBlock
        {
            Text = "Connected to the netplay peer.",
            Margin = new Thickness(12, 6, 12, 10),
            Opacity = 0.75,
            TextWrapping = TextWrapping.Wrap,
        };

        var panel = new DockPanel();
        DockPanel.SetDock(composer, Dock.Bottom);
        DockPanel.SetDock(_status, Dock.Bottom);
        panel.Children.Add(composer);
        panel.Children.Add(_status);
        panel.Children.Add(_scroll);
        Content = panel;

        KeyDown += OnWindowKeyDown;
        Opened += (_, _) => _input.Focus();
    }

    /// <summary>Appends one line to the transcript. Must be called on the UI thread.</summary>
    /// <param name="speaker">Display name of the sender.</param>
    /// <param name="text">Sanitized message text.</param>
    public void Append(string speaker, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var line = new TextBlock
        {
            Text = $"{speaker}: {text}",
            TextWrapping = TextWrapping.Wrap,
            Opacity = string.Equals(speaker, "You", StringComparison.Ordinal) ? 1.0 : 0.85,
        };
        _log.Children.Add(line);
        while (_log.Children.Count > MaximumLogLines)
        {
            _log.Children.RemoveAt(0);
        }

        _scroll.ScrollToEnd();
    }

    /// <summary>Updates the composer availability when the session stops or reconnects.</summary>
    /// <param name="connected">Whether a session can accept messages.</param>
    public void SetConnected(bool connected)
    {
        _input.IsEnabled = connected;
        _sendButton.IsEnabled = connected;
        _status.Text = connected
            ? "Connected to the netplay peer."
            : "The netplay session is not connected.";
    }

    private void SendInput()
    {
        string text = _input.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return;
        }

        if (!_send(text))
        {
            _status.Text = "The netplay session is not connected.";
            return;
        }

        _input.Text = string.Empty;
        _input.Focus();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendInput();
            e.Handled = true;
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
