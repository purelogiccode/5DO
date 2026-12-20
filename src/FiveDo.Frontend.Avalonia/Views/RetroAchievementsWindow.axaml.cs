using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Account, notification, and achievement progress for RetroAchievements.</summary>
public partial class RetroAchievementsWindow : Window
{
    private readonly IAppLogger _logger = SerilogAppLogger.Create(LogCategory.Host);
    private readonly RetroAchievementsService _service;
    private readonly Action<RetroAchievementsSettings> _persist;
    private readonly Action<string>? _persistWebApiKey;
    private bool _initializing;
    private bool _closed;

    /// <summary>Creates an empty dialog for the XAML smoke test.</summary>
    public RetroAchievementsWindow()
        : this(
            new RetroAchievementsService(new ZeroAchievementMemory(), new RetroAchievementsSettings(), logger: Program.Logger),
            new RetroAchievementsSettings(),
            _ => { })
    {
    }

    /// <summary>Creates the RetroAchievements dialog.</summary>
    /// <param name="service">Achievement service owned by the shell.</param>
    /// <param name="settings">Current settings.</param>
    /// <param name="persist">Callback that saves updated settings.</param>
    /// <param name="persistWebApiKey">Optional callback that persists the web API key securely.</param>
    public RetroAchievementsWindow(
        RetroAchievementsService service,
        RetroAchievementsSettings settings,
        Action<RetroAchievementsSettings> persist,
        Action<string>? persistWebApiKey = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(persist);

        _service = service;
        _persist = persist;
        _persistWebApiKey = persistWebApiKey;
        _initializing = true;
        InitializeComponent();

        UsernameBox.Text = settings.Username;
        EnabledCheck.IsChecked = settings.Enabled;
        HardcoreCheck.IsChecked = settings.Hardcore;
        UnlockNotificationsCheck.IsChecked = settings.ShowNotifications;
        ProgressNotificationsCheck.IsChecked = settings.ShowProgressNotifications;
        LeaderboardNotificationsCheck.IsChecked = settings.ShowLeaderboardNotifications;
        ScreenshotOnUnlockCheck.IsChecked = settings.ScreenshotOnUnlock;
        IncludeUnofficialCheck.IsChecked = settings.IncludeUnofficialAchievements;
        RichPresenceCheck.IsChecked = settings.ShowRichPresence;
        UseTokenCheck.IsChecked = false;
        LeaderboardsList.SelectionChanged += OnLeaderboardSelectionChanged;
        _initializing = false;
        UpdateHardcoreNote();

        _service.StateChanged += OnStateChanged;
        _service.Notification += OnNotification;
        Update(_service.State);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _service.StateChanged -= OnStateChanged;
        _service.Notification -= OnNotification;
        base.OnClosed(e);
    }

    private void OnLogin(object? sender, RoutedEventArgs e)
    {
        AsyncEvent.Run(LoginAsync, "signing in to RetroAchievements");
    }

    private async Task LoginAsync()
    {
        string username = UsernameBox.Text?.Trim() ?? string.Empty;
        if (username.Length == 0)
        {
            StatusText.Text = "Enter a RetroAchievements username.";
            return;
        }

        string secret = SecretBox.Text ?? string.Empty;
        bool isToken = UseTokenCheck.IsChecked == true;
        if (secret.Length == 0)
        {
            RetroAchievementsSettings current = _service.Settings;
            if (string.IsNullOrEmpty(current.ApiToken))
            {
                StatusText.Text = "Enter a password or API token.";
                return;
            }

            secret = current.ApiToken;
            isToken = true;
        }

        LoginButton.IsEnabled = false;
        StatusText.Text = "Signing in...";
        try
        {
            RaLoginResult result = await _service.LoginAsync(username, secret, isToken).ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            if (result.Success)
            {
                SecretBox.Text = string.Empty;
                StatusText.Text = $"Signed in as {result.DisplayName}.";
                PersistFromInputs();
            }
            else
            {
                StatusText.Text = string.IsNullOrWhiteSpace(result.Error)
                    ? "Sign in failed."
                    : $"Sign in failed: {result.Error}";
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            if (!_closed)
            {
                StatusText.Text = $"Sign in failed: {exception.Message}";
            }
        }
        finally
        {
            if (!_closed)
            {
                LoginButton.IsEnabled = true;
            }
        }
    }

    private void OnLogout(object? sender, RoutedEventArgs e)
    {
        _service.Logout();
        RetroAchievementsSettings settings = _service.Settings;
        settings.ApiToken = string.Empty;
        _persist(settings);
        SecretBox.Text = string.Empty;
        StatusText.Text = "Signed out.";
    }

    private void OnSaveWebApiKey(object? sender, RoutedEventArgs e)
    {
        string key = WebApiKeyBox.Text?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            StatusText.Text = "Enter a RetroAchievements web API key first.";
            return;
        }

        _service.SetWebApiKey(key);
        _persistWebApiKey?.Invoke(key);
        WebApiKeyBox.Text = string.Empty;
        StatusText.Text = _persistWebApiKey is null
            ? "Web API key saved for this session."
            : "Web API key saved.";
    }

    private void OnClearWebApiKey(object? sender, RoutedEventArgs e)
    {
        _service.SetWebApiKey(string.Empty);
        _persistWebApiKey?.Invoke(string.Empty);
        WebApiKeyBox.Text = string.Empty;
        StatusText.Text = "Web API key cleared.";
    }

    private void OnOptionsChanged(object? sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        bool hardcore = HardcoreCheck.IsChecked == true;
        RichPresenceCheck.IsEnabled = !hardcore;
        if (hardcore)
        {
            RichPresenceCheck.IsChecked = true;
        }

        UpdateHardcoreNote();
        PersistFromInputs();
    }

    private void UpdateHardcoreNote()
    {
        HardcoreNote.IsVisible = HardcoreCheck.IsChecked == true
            && !RetroAchievementsCompliance.HardcoreApproved;
        HardcoreNote.Text = HardcoreNote.IsVisible
            ? "Hardcore is pending RetroAchievements client approval. Until 5DO is recognized, the server treats hardcore unlocks as casual. Enabling it resets the current game."
            : string.Empty;
    }

    private void PersistFromInputs()
    {
        RetroAchievementsSettings current = _service.Settings;
        bool hardcore = HardcoreCheck.IsChecked == true;
        var settings = new RetroAchievementsSettings
        {
            Enabled = EnabledCheck.IsChecked == true,
            Username = UsernameBox.Text?.Trim() ?? current.Username,
            ApiToken = current.ApiToken,
            Hardcore = hardcore,
            ShowNotifications = UnlockNotificationsCheck.IsChecked == true,
            ShowProgressNotifications = ProgressNotificationsCheck.IsChecked == true,
            ShowRichPresence = hardcore || RichPresenceCheck.IsChecked == true,
            ShowLeaderboardNotifications = LeaderboardNotificationsCheck.IsChecked == true,
            ScreenshotOnUnlock = ScreenshotOnUnlockCheck.IsChecked == true,
            IncludeUnofficialAchievements = IncludeUnofficialCheck.IsChecked == true,
            Host = current.Host,
        };

        _persist(settings);
    }

    private void OnStateChanged(object? sender, RetroAchievementsStateEventArgs e)
    {
        if (_closed)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => Update(e.State));
    }

    private void OnNotification(object? sender, AchievementNotificationEventArgs e)
    {
        if (_closed || e.Notification.Kind != AchievementNotificationKind.Error)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => StatusText.Text = e.Notification.Message);
    }

    private void Update(RetroAchievementsState state)
    {
        if (_closed)
        {
            return;
        }

        _initializing = true;
        EnabledCheck.IsChecked = state.Enabled;
        HardcoreCheck.IsChecked = state.Hardcore;
        RichPresenceCheck.IsEnabled = !state.Hardcore;
        if (state.Hardcore)
        {
            RichPresenceCheck.IsChecked = true;
        }

        UsernameBox.Text = string.IsNullOrWhiteSpace(state.Username) ? UsernameBox.Text : state.Username;
        _initializing = false;
        UpdateHardcoreNote();

        StatusText.Text = string.IsNullOrWhiteSpace(state.Error)
            ? state.Status
            : $"{state.Status} {state.Error}";

        var pendingParts = new List<string>();
        if (state.PendingUnlocks > 0)
        {
            pendingParts.Add($"{state.PendingUnlocks} unlocks");
        }

        if (state.PendingLeaderboardScores > 0)
        {
            pendingParts.Add($"{state.PendingLeaderboardScores} leaderboard scores");
        }

        string pending = pendingParts.Count > 0
            ? $"\n{string.Join(", ", pendingParts)} pending sync"
            : string.Empty;
        TotalsText.Text = state.GameLoaded
            ? $"{state.UnlockedAchievements}/{state.TotalAchievements} unlocked\n{state.UnlockedPoints}/{state.TotalPoints} pts{pending}"
            : state.LoggedIn
                ? $"{state.Score} hardcore\n{state.SoftcoreScore} softcore{pending}"
                : string.Empty;

        RichPresenceText.Text = state.Enabled && RichPresenceCheck.IsChecked == true
            ? state.RichPresence
            : string.Empty;

        AchievementsList.ItemsSource = state.Achievements;
        LeaderboardsList.ItemsSource = state.Leaderboards;
        LeaderboardsEmptyText.IsVisible = state.Leaderboards.Count == 0;
        FooterText.Text = state.GameLoaded
            ? $"Game {state.GameId}: {state.GameTitle} | hash {state.GameHash}"
            : string.IsNullOrEmpty(state.GameHash)
                ? "No game has been hashed yet."
                : $"Disc hash {state.GameHash}";
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnLeaderboardSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        bool selected = LeaderboardsList.SelectedItem is LeaderboardProgress;
        LeaderboardPageButton.IsEnabled = selected;
        ViewEntriesButton.IsEnabled = selected;
    }

    private void OnViewLeaderboardEntries(object? sender, RoutedEventArgs e)
    {
        if (LeaderboardsList.SelectedItem is not LeaderboardProgress leaderboard)
        {
            return;
        }

        AsyncEvent.Run(
            async () =>
            {
                var window = new LeaderboardEntriesWindow(_service, leaderboard);
                await window.ShowDialog(this).ConfigureAwait(true);
            },
            "loading leaderboard entries");
    }

    private void OnOpenLeaderboardPage(object? sender, RoutedEventArgs e)
    {
        if (LeaderboardsList.SelectedItem is not LeaderboardProgress leaderboard)
        {
            return;
        }

        try
        {
            Uri uri = RetroAchievementsLinks.LeaderboardPage(_service.Settings.Host, leaderboard.Id);
            using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true,
            });
            if (process is null)
            {
                StatusText.Text = "The leaderboard page could not be opened.";
            }
        }
        catch (Exception exception) when (exception is ArgumentException
            or InvalidOperationException
            or NotSupportedException
            or System.ComponentModel.Win32Exception)
        {
            StatusText.Text = $"The leaderboard page could not be opened: {exception.Message}";
            _logger.Debug(exception, "The RetroAchievements leaderboard page could not be opened.");
        }
    }
}

