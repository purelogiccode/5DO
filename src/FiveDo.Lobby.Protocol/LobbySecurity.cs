using System;

namespace FiveDo.Lobby.Protocol;

/// <summary>
/// TLS and downgrade policy shared by the 5DO lobby HTTP and WebSocket clients.
/// </summary>
/// <remarks>
/// HTTPS and WSS are required by default. Plain HTTP/WS is accepted only when the caller
/// passes <c>allowInsecureLan: true</c>, which corresponds to the explicit LAN-debug
/// opt-in exposed by the CLI and desktop shell.
/// </remarks>
public static class LobbyTlsPolicy
{
    /// <summary>Validates a lobby HTTP base URI.</summary>
    /// <param name="uri">Candidate lobby URI.</param>
    /// <param name="allowInsecureLan">Whether explicit plain-HTTP LAN debugging was opted in.</param>
    /// <param name="parameterName">Parameter name for exceptions.</param>
    /// <exception cref="ArgumentException">Thrown when the URI is not allowed by the policy.</exception>
    public static void ValidateBaseUri(Uri uri, bool allowInsecureLan, string parameterName = "uri")
    {
        ArgumentNullException.ThrowIfNull(uri, parameterName);
        if (!uri.IsAbsoluteUri)
        {
            throw new ArgumentException("The lobby URI must be absolute.", parameterName);
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            if (allowInsecureLan)
            {
                return;
            }

            throw new ArgumentException(
                "The lobby requires HTTPS. Use --allow-insecure-lobby only for explicit LAN debugging.",
                parameterName);
        }

        throw new ArgumentException("The lobby URI must use HTTP or HTTPS.", parameterName);
    }

    /// <summary>Creates the signaling WebSocket URI, upgrading to WSS unless LAN debug is explicitly allowed.</summary>
    /// <param name="lobbyUri">Lobby base URI.</param>
    /// <param name="room">Room connection information.</param>
    /// <param name="allowInsecureLan">Whether plain WS was explicitly allowed for LAN debugging.</param>
    /// <returns>The WebSocket URI.</returns>
    public static Uri CreateSignalUri(
        Uri lobbyUri,
        RoomConnectionInfo room,
        bool allowInsecureLan)
    {
        ArgumentNullException.ThrowIfNull(lobbyUri);
        ArgumentNullException.ThrowIfNull(room);
        ValidateBaseUri(lobbyUri, allowInsecureLan, nameof(lobbyUri));
        bool secure = string.Equals(lobbyUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var builder = new UriBuilder(
            secure ? "wss" : "ws",
            room.Signal.Host,
            room.Signal.Port,
            room.SignalPath)
        {
            Query = $"room={Uri.EscapeDataString(room.JoinCode)}",
        };
        return builder.Uri;
    }

    /// <summary>Gets whether a response request URI stayed on the required secure scheme.</summary>
    /// <param name="uri">Final request URI, when available.</param>
    /// <param name="allowInsecureLan">Whether plain HTTP was allowed.</param>
    /// <returns><see langword="true"/> when the scheme is acceptable.</returns>
    public static bool IsAllowedResponseUri(Uri? uri, bool allowInsecureLan)
    {
        if (uri is null)
        {
            return true;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return allowInsecureLan
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
    }
}
