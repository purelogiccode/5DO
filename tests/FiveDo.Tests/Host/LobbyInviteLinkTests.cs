using System;
using FiveDo.Host.Netplay.Lobby;

namespace FiveDo.Tests.Host;

/// <summary>Covers shareable lobby invite links (NET-03).</summary>
public sealed class LobbyInviteLinkTests
{
    [Fact]
    public void Create_AddsTheCodeAndPreservesOtherParameters()
    {
        string link = LobbyInviteLink.Create(
            new Uri("https://lobby.example.com/base?region=eu"),
            " abc123 ");

        Assert.Equal(
            "https://lobby.example.com/base?region=eu&join=ABC123",
            link);
    }

    [Theory]
    [InlineData("ABC123", null)]
    [InlineData("abc123", null)]
    [InlineData("https://lobby.example.com/base?region=eu&join=ABC123", "https://lobby.example.com/base?region=eu")]
    [InlineData("https://lobby.example.com/base?join=abc123", "https://lobby.example.com/base")]
    [InlineData("https://lobby.example.com/base/join/ABC123", "https://lobby.example.com/base")]
    public void TryParse_AcceptsCodesAndInviteLinks(string input, string? expectedLobby)
    {
        Assert.True(LobbyInviteLink.TryParse(input, out Uri? lobby, out string code));
        Assert.Equal("ABC123", code);
        if (expectedLobby is null)
        {
            Assert.Null(lobby);
        }
        else
        {
            Assert.Equal(expectedLobby, lobby?.AbsoluteUri);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABC12")]
    [InlineData("ABC1234")]
    [InlineData("AB-123")]
    [InlineData("ftp://lobby.example.com/?join=ABC123")]
    [InlineData("https://lobby.example.com/?join=bad")]
    [InlineData("not a link")]
    public void TryParse_RejectsInvalidInput(string input)
    {
        Assert.False(LobbyInviteLink.TryParse(input, out Uri? lobby, out string code));
        Assert.Null(lobby);
        Assert.Equal(string.Empty, code);
    }

    [Fact]
    public void Create_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() => LobbyInviteLink.Create(new Uri("ftp://x"), "ABC123"));
        Assert.Throws<ArgumentException>(() => LobbyInviteLink.Create(new Uri("https://x"), "short"));
    }
}
