using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Shows remote RetroAchievements leaderboard entries for one board.</summary>
internal sealed class LeaderboardEntriesWindow : Window
{
    private readonly RetroAchievementsService _service;
    private readonly LeaderboardProgress _leaderboard;
    private readonly TextBlock _status;
    private readonly ProgressBar _progress;
    private readonly StackPanel _entries;

    /// <summary>Creates the entries dialog.</summary>
    /// <param name="service">Achievement service.</param>
    /// <param name="leaderboard">Selected leaderboard.</param>
    public LeaderboardEntriesWindow(
        RetroAchievementsService service,
        LeaderboardProgress leaderboard)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(leaderboard);

        _service = service;
        _leaderboard = leaderboard;
        Title = "Leaderboard entries";
        Width = 580;
        Height = 540;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var heading = new TextBlock
        {
            Text = leaderboard.Title,
            FontSize = 19,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        var subtitle = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(leaderboard.Description)
                ? $"{leaderboard.Format} · {(leaderboard.LowerIsBetter ? "lower is better" : "higher is better")}"
                : $"{leaderboard.Description}\n{leaderboard.Format} · {(leaderboard.LowerIsBetter ? "lower is better" : "higher is better")}",
            Opacity = 0.75,
            TextWrapping = TextWrapping.Wrap,
        };
        _status = new TextBlock
        {
            Text = "Loading entries...",
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
        };
        _progress = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 6,
        };
        _entries = new StackPanel { Spacing = 2 };
        var scroll = new ScrollViewer
        {
            Content = _entries,
            HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };

        var close = new Button
        {
            Content = "Close",
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        close.Click += (_, _) => Close();

        var panel = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
        };
        panel.Children.Add(heading);
        panel.Children.Add(subtitle);
        panel.Children.Add(_progress);
        panel.Children.Add(_status);
        panel.Children.Add(scroll);
        panel.Children.Add(close);
        Content = panel;
        Opened += (_, _) => AsyncEvent.Run(LoadAsync, "loading leaderboard entries");
    }

    private async Task LoadAsync()
    {
        RaLeaderboardEntriesResult result = await _service
            .GetLeaderboardEntriesAsync(_leaderboard.Id, count: 50)
            .ConfigureAwait(true);
        _progress.IsVisible = false;
        if (!result.Success)
        {
            _status.Text = result.Error;
            return;
        }

        _status.Text = result.Total > result.Count
            ? $"Showing {result.Count} of {result.Total} entries."
            : $"{result.Total} entries.";
        _entries.Children.Clear();
        if (result.Entries.Count == 0)
        {
            _entries.Children.Add(new TextBlock
            {
                Text = "No entries have been submitted for this leaderboard.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        _entries.Children.Add(CreateRow("Rank", "Player", "Score", "Submitted", header: true));
        foreach (RaLeaderboardEntry entry in result.Entries)
        {
            string score = string.IsNullOrWhiteSpace(entry.FormattedScore)
                ? entry.Score.ToString(CultureInfo.CurrentCulture)
                : entry.FormattedScore;
            string submitted = entry.DateSubmitted == default
                ? string.Empty
                : entry.DateSubmitted.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);
            _entries.Children.Add(CreateRow(
                entry.Rank.ToString(CultureInfo.CurrentCulture),
                entry.User,
                score,
                submitted,
                header: false));
        }
    }

    private static Grid CreateRow(
        string rank,
        string player,
        string score,
        string submitted,
        bool header)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("52,*,110,150"),
            Margin = new Thickness(0, header ? 0 : 2),
        };
        AddText(rank, 0, HorizontalAlignment.Left, header);
        AddText(player, 1, HorizontalAlignment.Left, header);
        AddText(score, 2, HorizontalAlignment.Right, header);
        AddText(submitted, 3, HorizontalAlignment.Right, header);
        return row;

        void AddText(string text, int column, HorizontalAlignment alignment, bool bold)
        {
            var block = new TextBlock
            {
                Text = text,
                TextAlignment = alignment == HorizontalAlignment.Right
                    ? TextAlignment.Right
                    : TextAlignment.Left,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = bold ? 0.75 : 1.0,
                FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            };
            Grid.SetColumn(block, column);
            row.Children.Add(block);
        }
    }
}
