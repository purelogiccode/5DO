using System;
using System.Net;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Lobby.Protocol;

namespace FiveDo.Tests.Frontend;

public sealed class LobbyErrorMessagesTests
{
    [Theory]
    [InlineData("room_not_found", "Room code not found")]
    [InlineData("room_expired", "expired")]
    [InlineData("room_full", "full")]
    [InlineData("lobby_full", "full")]
    [InlineData("content_mismatch", "different disc")]
    [InlineData("protocol_mismatch", "protocol version")]
    [InlineData("emulator_mismatch", "different emulator")]
    [InlineData("unauthorized", "no longer valid")]
    [InlineData("room_quota", "Too many lobby rooms")]
    public void Describe_MapsKnownLobbyCodes(string code, string expected)
    {
        var exception = new LobbyApiException(HttpStatusCode.NotFound, code, "server detail");

        Assert.Contains(
            expected,
            LobbyErrorMessages.Describe(exception),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Describe_KeepsTheServerDetailForUnknownCodes()
    {
        var exception = new LobbyApiException(
            HttpStatusCode.BadRequest,
            "unexpected_code",
            "The server said something specific.");

        Assert.Equal("The server said something specific.", LobbyErrorMessages.Describe(exception));
    }

    [Fact]
    public void IsExpected_IsTrueForClientErrorsAndFalseForServerErrors()
    {
        Assert.True(LobbyErrorMessages.IsExpected(
            new LobbyApiException(HttpStatusCode.NotFound, "room_not_found", "x")));
        Assert.True(LobbyErrorMessages.IsExpected(
            new LobbyApiException(HttpStatusCode.Conflict, "content_mismatch", "x")));
        Assert.False(LobbyErrorMessages.IsExpected(
            new LobbyApiException(HttpStatusCode.InternalServerError, "lobby_error", "x")));
    }
}
