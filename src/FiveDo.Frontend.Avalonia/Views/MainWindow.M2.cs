using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using FiveDo.Host.M2;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// 3DO M2 sibling-core launch entry point.
/// </summary>
public partial class MainWindow
{
    private M2Window? _m2Window;

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnOpenM2Async(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(OpenM2Async, "opening a 3DO M2 set", _logger);
    }

    private async Task OpenM2Async()
    {
        if (_m2Window is { } existing)
        {
            existing.Activate();
            return;
        }

        M2LoadedMedia? media = await M2LaunchWindow.ShowAsync(this).ConfigureAwait(true);
        if (media is null)
        {
            return;
        }

        var window = new M2Window(media, _settings, _logger);
        _m2Window = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_m2Window, window))
            {
                _m2Window = null;
            }
        };
        window.Show(this);
        StatusText.Text = $"3DO M2 running: {media.Board.DisplayName}.";
    }
}
