using System;
using System.Linq;

namespace FiveDo.Host.Netplay.Lobby;

/// <summary>
/// Creates and parses shareable lobby invite links. The link is the configured lobby URL
/// with a <c>join=CODE</c> query parameter; 5DO accepts either that link or the bare code
/// in the join field. The lobby service itself does not need a new route.
/// </summary>
public static class LobbyInviteLink
{
    /// <summary>Gets the invite query parameter name.</summary>
    public const string JoinParameter = "join";

    /// <summary>Creates an invite link for a lobby and room code.</summary>
    /// <param name="lobbyUri">Absolute HTTP or HTTPS lobby URL.</param>
    /// <param name="joinCode">Six-character room code.</param>
    /// <returns>The shareable invite link.</returns>
    public static string Create(Uri lobbyUri, string? joinCode)
    {
        ArgumentNullException.ThrowIfNull(lobbyUri);
        if (!IsHttp(lobbyUri))
        {
            throw new ArgumentException("The lobby URL must use HTTP or HTTPS.", nameof(lobbyUri));
        }

        if (!IsJoinCode(joinCode))
        {
            throw new ArgumentException("The room code must contain six letters or digits.", nameof(joinCode));
        }

        var builder = new UriBuilder(lobbyUri);
        var parameters = SplitQuery(builder.Query)
            .Where(pair => !string.Equals(GetKey(pair), JoinParameter, StringComparison.OrdinalIgnoreCase))
            .ToList();
        parameters.Add($"{JoinParameter}={joinCode!.Trim().ToUpperInvariant()}");
        builder.Query = string.Join('&', parameters);
        return builder.Uri.AbsoluteUri;
    }

    /// <summary>Parses a bare room code or a lobby invite link.</summary>
    /// <param name="text">Room code or invite URL.</param>
    /// <param name="lobbyUri">
    /// The lobby base URL carried by the link, or <see langword="null"/> for a bare code.
    /// </param>
    /// <param name="joinCode">Normalized six-character room code.</param>
    /// <returns><see langword="true"/> when the input is a valid code or invite link.</returns>
    public static bool TryParse(string? text, out Uri? lobbyUri, out string joinCode)
    {
        lobbyUri = null;
        joinCode = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim();
        if (IsJoinCode(text))
        {
            joinCode = text.ToUpperInvariant();
            return true;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) || !IsHttp(uri))
        {
            return false;
        }

        foreach (var pair in SplitQuery(uri.Query))
        {
            if (!string.Equals(GetKey(pair), JoinParameter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int separator = pair.IndexOf('=');
            string value = separator < 0 ? string.Empty : Uri.UnescapeDataString(pair[(separator + 1)..]);
            if (!IsJoinCode(value))
            {
                continue;
            }

            joinCode = value.Trim().ToUpperInvariant();
            lobbyUri = RemoveQueryParameter(uri, JoinParameter);
            return true;
        }

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length >= 2
            && string.Equals(segments[^2], "join", StringComparison.OrdinalIgnoreCase)
            && IsJoinCode(segments[^1]))
        {
            joinCode = segments[^1].ToUpperInvariant();
            string basePath = "/" + string.Join('/', segments[..^2]);
            var builder = new UriBuilder(uri)
            {
                Path = basePath.Length == 1 ? "/" : basePath,
                Query = string.Empty,
            };
            lobbyUri = builder.Uri;
            return true;
        }

        return false;
    }

    /// <summary>Returns whether the value is a six-character alphanumeric room code.</summary>
    /// <param name="value">Candidate code.</param>
    /// <returns><see langword="true"/> for exactly six ASCII letters or digits.</returns>
    public static bool IsJoinCode(string? value)
    {
        if (value is null)
        {
            return false;
        }

        value = value.Trim();
        if (value.Length != 6)
        {
            return false;
        }

        foreach (char character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static string[] SplitQuery(string query)
    {
        return query
            .TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string GetKey(string pair)
    {
        int separator = pair.IndexOf('=');
        return Uri.UnescapeDataString(separator < 0 ? pair : pair[..separator]);
    }

    private static Uri RemoveQueryParameter(Uri uri, string name)
    {
        var builder = new UriBuilder(uri);
        string[] kept = SplitQuery(builder.Query)
            .Where(pair => !string.Equals(GetKey(pair), name, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        builder.Query = string.Join('&', kept);
        return builder.Uri;
    }

    private static bool IsHttp(Uri uri)
    {
        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
    }
}
