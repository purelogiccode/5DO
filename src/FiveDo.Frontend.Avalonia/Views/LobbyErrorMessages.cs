using System.Net;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Turns expected lobby API rejections into actionable desktop messages.
/// </summary>
internal static class LobbyErrorMessages
{
    /// <summary>Gets whether an API rejection is an expected client-side error.</summary>
    /// <param name="exception">Lobby API exception.</param>
    /// <returns><see langword="true"/> for 4xx responses.</returns>
    internal static bool IsExpected(LobbyApiException exception)
    {
        return exception.StatusCode >= HttpStatusCode.BadRequest
            && exception.StatusCode < HttpStatusCode.InternalServerError;
    }

    /// <summary>Gets a user-facing description for a lobby API rejection.</summary>
    /// <param name="exception">Lobby API exception.</param>
    /// <returns>The actionable message.</returns>
    internal static string Describe(LobbyApiException exception)
    {
        return exception.Code switch
        {
            "room_not_found" =>
                "Room code not found. Check the six-character code, or ask the host to create a new room.",
            "room_expired" =>
                "That room has expired. Ask the host to create a new room.",
            "room_full" or "lobby_full" =>
                "That room is already full.",
            "spectators_disabled" =>
                "That room does not accept spectators. Ask the host to create a room with spectator slots.",
            "spectators_full" =>
                "That room's spectator slots are full.",
            "https_required" =>
                "This lobby requires HTTPS. Use an https:// lobby URL.",
            "content_mismatch" =>
                "The host is using a different disc. Both players must use the same disc and content hash.",
            "protocol_mismatch" =>
                "The host is using a different netplay protocol version. Update both clients.",
            "emulator_mismatch" =>
                "That room was created by a different emulator.",
            "unauthorized" =>
                "The room token is no longer valid. Ask the host to create a new room.",
            "room_quota" =>
                "Too many lobby rooms were created from this network. Try again later.",
            _ => exception.Message,
        };
    }
}
