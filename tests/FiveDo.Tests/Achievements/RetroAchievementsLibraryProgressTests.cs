using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;

namespace FiveDo.Tests.Achievements;

/// <summary>Covers UX-39 RetroAchievements progress without booting a disc.</summary>
public sealed class RetroAchievementsLibraryProgressTests
{
    [Fact]
    public async Task LoadFromHash_CountsOfficialAchievementsAndPoints()
    {
        var handler = new StubHandler();
        using var http = new HttpClient(handler);
        var settings = new RetroAchievementsSettings
        {
            Enabled = true,
            Username = "player",
            ApiToken = "token",
            Hardcore = false,
        };

        LibraryAchievementProgress progress = await RetroAchievementsLibraryProgress
            .LoadFromHashAsync("0123456789abcdef0123456789abcdef", settings, http);

        Assert.True(progress.Success);
        Assert.Equal("Test Game", progress.GameTitle);
        Assert.Equal(77u, progress.GameId);
        Assert.Equal(2, progress.TotalAchievements);
        Assert.Equal(1, progress.UnlockedAchievements);
        Assert.Equal(75u, progress.TotalPoints);
        Assert.Equal(25u, progress.UnlockedPoints);
    }

    [Fact]
    public async Task LoadFromHash_ReportsDisabledAndSignedOutStates()
    {
        using var http = new HttpClient(new StubHandler());
        var disabled = await RetroAchievementsLibraryProgress.LoadFromHashAsync(
            "hash",
            new RetroAchievementsSettings { Enabled = false },
            http);
        Assert.False(disabled.Success);
        Assert.Contains("disabled", disabled.Error, StringComparison.OrdinalIgnoreCase);

        var signedOut = await RetroAchievementsLibraryProgress.LoadFromHashAsync(
            "hash",
            new RetroAchievementsSettings { Enabled = true },
            http);
        Assert.False(signedOut.Success);
        Assert.Contains("Sign in", signedOut.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoadFromHash_ReportsUnknownDisc()
    {
        var handler = new StubHandler { GameIdResponse = """{"Success":false,"Error":"Unknown hash"}""" };
        using var http = new HttpClient(handler);
        var settings = new RetroAchievementsSettings
        {
            Enabled = true,
            Username = "player",
            ApiToken = "token",
        };

        LibraryAchievementProgress progress = await RetroAchievementsLibraryProgress
            .LoadFromHashAsync("hash", settings, http);

        Assert.False(progress.Success);
        Assert.Equal("Unknown hash", progress.Error);
    }

    [Fact]
    public async Task LoadFromHash_PropagatesCallerCancellation()
    {
        using var http = new HttpClient(new StubHandler());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var settings = new RetroAchievementsSettings
        {
            Enabled = true,
            Username = "player",
            ApiToken = "token",
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RetroAchievementsLibraryProgress.LoadFromHashAsync(
                "hash",
                settings,
                http,
                cancellationToken: cancellation.Token));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public string GameIdResponse { get; set; } = """{"Success":true,"GameID":77}""";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var action = ReadFormValue(body, "r");
            var json = action switch
            {
                "gameid" => GameIdResponse,
                "patch" => """
                    {
                      "Success": true,
                      "PatchData": {
                        "ID": 77,
                        "Title": "Test Game",
                        "ConsoleID": 43,
                        "ImageIcon": "/Images/00077.png",
                        "RichPresencePatch": "",
                        "Achievements": [
                          {"ID":10,"Title":"First","Description":"One","Flags":3,"Points":25,"MemAddr":"0xH0=1","Author":"A","BadgeName":"0010"},
                          {"ID":11,"Title":"Second","Description":"Two","Flags":3,"Points":50,"MemAddr":"0xH0=2","Author":"A","BadgeName":"0011"},
                          {"ID":12,"Title":"Unofficial","Description":"Three","Flags":5,"Points":10,"MemAddr":"0xH0=3","Author":"A","BadgeName":"0012"}
                        ],
                        "Leaderboards": []
                      }
                    }
                    """,
                "unlocks" => """{"Success":true,"UserUnlocks":[10]}""",
                _ => """{"Success":false,"Error":"Unexpected action"}""",
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }

        private static string ReadFormValue(string body, string key)
        {
            foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = pair.IndexOf('=');
                if (separator > 0
                    && string.Equals(
                        Uri.UnescapeDataString(pair[..separator]),
                        key,
                        StringComparison.Ordinal))
                {
                    return Uri.UnescapeDataString(pair[(separator + 1)..]);
                }
            }

            return string.Empty;
        }
    }
}
