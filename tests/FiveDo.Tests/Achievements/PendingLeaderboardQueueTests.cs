using System;
using System.IO;
using System.Text;
using FiveDo.Achievements;

namespace FiveDo.Tests.Achievements;

public sealed class PendingLeaderboardQueueTests
{
    [Fact]
    public void RoundTripsEntriesThroughDisk()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            var queue = new PendingLeaderboardQueue(path);
            var entry = new PendingLeaderboardScore(
                1234,
                1009,
                "f51d8d468bb19f621777fedd3e025365",
                "player",
                72000,
                DateTimeOffset.UtcNow.AddSeconds(-5),
                "Fastest Lap");

            Assert.True(queue.Add(entry));
            Assert.Equal(1, queue.Count);

            var reloaded = new PendingLeaderboardQueue(path);
            PendingLeaderboardScore loaded = Assert.Single(reloaded.Snapshot());
            Assert.Equal(entry.LeaderboardId, loaded.LeaderboardId);
            Assert.Equal(entry.GameId, loaded.GameId);
            Assert.Equal(entry.Score, loaded.Score);
            Assert.Equal(entry.Username, loaded.Username);
            Assert.Equal(entry.Title, loaded.Title);

            Assert.True(reloaded.Remove(1234, "player"));
            Assert.Equal(0, reloaded.Count);
            Assert.Equal(0, new PendingLeaderboardQueue(path).Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DeduplicatesTheSameScore()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            var queue = new PendingLeaderboardQueue(path);
            PendingLeaderboardScore entry = Entry(score: 72000);

            Assert.True(queue.Add(entry));
            Assert.False(queue.Add(entry));
            Assert.True(queue.Add(Entry(score: 72001)));
            Assert.Equal(2, queue.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RejectsEntriesWithoutRequiredIdentity()
    {
        var queue = new PendingLeaderboardQueue(path: null);

        Assert.False(queue.Add(Entry(leaderboardId: 0)));
        Assert.False(queue.Add(Entry(gameId: 0)));
        Assert.False(queue.Add(Entry(gameHash: "")));
        Assert.False(queue.Add(Entry(username: "")));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void DoesNotQuarantineOnATransientReadFailure()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            File.WriteAllText(path, "not json", Encoding.UTF8);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var queue = new PendingLeaderboardQueue(path);
                Assert.Equal(0, queue.Count);
            }

            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".bad"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SkipsOnlyTheEntryWithAnOutOfRangeTimestamp()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            long completedAt = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
            string payload = $$"""
                {"version":1,"entries":[
                  {"leaderboardId":1,"gameId":1009,"gameHash":"hash","username":"player","score":10,"completedAt":{{completedAt}},"title":"Valid"},
                  {"leaderboardId":2,"gameId":1009,"gameHash":"hash","username":"player","score":20,"completedAt":99999999999999,"title":"Invalid"}
                ]}
                """;
            string checksum = Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
            string wrapper = $$"""{"payload":"{{Convert.ToBase64String(Encoding.UTF8.GetBytes(payload))}}","sha256":"{{checksum}}"}""";
            File.WriteAllText(path, wrapper);

            var queue = new PendingLeaderboardQueue(path);

            Assert.Equal(1, queue.Count);
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".bad"));
            PendingLeaderboardScore loaded = Assert.Single(queue.Snapshot());
            Assert.Equal(1u, loaded.LeaderboardId);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void QuarantinesInvalidChecksum()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            File.WriteAllText(
                path,
                """{"payload":"eyJlbnRyaWVzIjpbXX0=","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""",
                Encoding.UTF8);

            var queue = new PendingLeaderboardQueue(path);
            Assert.Equal(0, queue.Count);
            Assert.False(File.Exists(path));
            Assert.True(File.Exists(path + ".bad"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RemoveSpecificScore_LeavesOtherScoresForTheSameBoard()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            var queue = new PendingLeaderboardQueue(path);
            PendingLeaderboardScore first = Entry(score: 100);
            PendingLeaderboardScore second = Entry(score: 200);
            Assert.True(queue.Add(first));
            Assert.True(queue.Add(second));

            Assert.True(queue.Remove(first));
            PendingLeaderboardScore remaining = Assert.Single(queue.Snapshot());
            Assert.Equal(200, remaining.Score);
            Assert.Equal(1, new PendingLeaderboardQueue(path).Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Add_ReturnsFalseWhenTheQueueCannotBeSaved()
    {
        string directory = CreateDirectory();
        string blocker = Path.Combine(directory, "file");
        try
        {
            File.WriteAllText(blocker, "not a directory");
            var queue = new PendingLeaderboardQueue(Path.Combine(blocker, "leaderboards.json"));

            Assert.False(queue.Add(Entry()));
            Assert.Equal(0, queue.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void QuarantinesNonObjectPayload()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "leaderboards.json");
        try
        {
            byte[] payload = Encoding.UTF8.GetBytes("[]");
            string checksum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payload));
            string wrapper = $$"""{"payload":"{{Convert.ToBase64String(payload)}}","sha256":"{{checksum}}"}""";
            File.WriteAllText(path, wrapper, Encoding.UTF8);

            var queue = new PendingLeaderboardQueue(path);

            Assert.Equal(0, queue.Count);
            Assert.False(File.Exists(path));
            Assert.True(File.Exists(path + ".bad"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static PendingLeaderboardScore Entry(
        uint leaderboardId = 1234,
        uint gameId = 1009,
        string gameHash = "f51d8d468bb19f621777fedd3e025365",
        string username = "player",
        int score = 72000) => new(
        leaderboardId,
        gameId,
        gameHash,
        username,
        score,
        DateTimeOffset.UtcNow,
        "Fastest Lap");

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "5do-ra-leaderboard-queue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
