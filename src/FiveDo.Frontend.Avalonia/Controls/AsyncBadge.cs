using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// An image that loads a RetroAchievements badge URL asynchronously. Successful images are
/// cached in memory for the process lifetime; invalid schemes, failures, and oversized
/// responses leave the badge empty instead of surfacing an error to the list.
/// </summary>
public sealed class AsyncBadge : Image
{
    private readonly IAppLogger _logger;
    /// <summary>Identifies the <see cref="Url"/> property.</summary>
    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<AsyncBadge, string?>(nameof(Url));

    private const int MaximumBytes = 1024 * 1024;
    private const int BufferSize = 16 * 1024;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    private static readonly ConcurrentDictionary<string, Bitmap> Cache =
        new(StringComparer.Ordinal);

    private CancellationTokenSource? _loadCancellation;

    static AsyncBadge()
    {
        UrlProperty.Changed.AddClassHandler<AsyncBadge>(
            static (badge, args) => badge.OnUrlChanged(args));
    }

    /// <summary>Initializes a new instance of the <see cref="AsyncBadge"/> class.</summary>
    public AsyncBadge()
        : this(null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AsyncBadge"/> class.</summary>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public AsyncBadge(IAppLogger? logger)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
    }

    /// <summary>Gets or sets the badge image URL.</summary>
    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CancelLoad();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnUrlChanged(AvaloniaPropertyChangedEventArgs args)
    {
        CancelLoad();
        Source = null;
        if (!BadgeUrlPolicy.TryCreate(args.NewValue as string, out Uri? uri))
        {
            return;
        }

        if (Cache.TryGetValue(uri.AbsoluteUri, out Bitmap? cached))
        {
            Source = cached;
            return;
        }

        var cancellation = new CancellationTokenSource();
        _loadCancellation = cancellation;
        _ = LoadAsync(uri, cancellation.Token);
    }

    private void CancelLoad()
    {
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = null;
    }

    private async Task LoadAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await Http
                .GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaximumBytes)
            {
                return;
            }

            using Stream stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            using var memory = new MemoryStream();
            byte[] buffer = new byte[BufferSize];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (memory.Length + read > MaximumBytes)
                {
                    return;
                }

                memory.Write(buffer, 0, read);
            }

            memory.Position = 0;
            byte[] bytes = memory.ToArray();
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                Bitmap bitmap;
                try
                {
                    using var decoded = new MemoryStream(bytes);
                    bitmap = new Bitmap(decoded);
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidDataException)
                {
                    _logger.Debug(
                        string.Create(CultureInfo.InvariantCulture, $"RetroAchievements badge {uri} could not be decoded."),
                        exception);
                    return;
                }

                Cache[uri.AbsoluteUri] = bitmap;
                Source = bitmap;
            }).GetTask().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or TaskCanceledException
            or IOException
            or InvalidDataException
            or NotSupportedException)
        {
            _logger.Debug(
                string.Create(CultureInfo.InvariantCulture, $"RetroAchievements badge {uri} could not be loaded."),
                exception);
        }
    }
}
