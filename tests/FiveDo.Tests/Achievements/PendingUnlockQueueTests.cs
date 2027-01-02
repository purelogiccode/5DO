using System;
using System.IO;
using System.Text;
using FiveDo.Achievements;

namespace FiveDo.Tests.Achievements;

public sealed class PendingUnlockQueueTests
{
    [Fact]
    public void RoundTripsEntriesThroughDisk()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "pending.json");
        try
        {
            var queue = new PendingUnlockQueue(path);
            var entry = new PendingUnlock(
                579967,
                1009,
                "f51d8d468bb19f621777fedd3e025365",
                "player",
                false,
                DateTimeOffset.UtcNow.AddSeconds(-5),
                "Unfinished Dance",
                1);

            Assert.True(queue.Add(entry));
            Assert.True(queue.Contains(579967, "player", hardcore: false));
            Assert.Equal(1, queue.Count);

            var reloaded = new PendingUnlockQueue(path);
            Assert.Equal(1, reloaded.Count);
            PendingUnlock loaded = Assert.Single(reloaded.Snapshot());
            Assert.Equal(entry.AchievementId, loaded.AchievementId);
            Assert.Equal(entry.GameHash, loaded.GameHash);
            Assert.Equal(entry.Username, loaded.Username);
            Assert.Equal(entry.Hardcore, loaded.Hardcore);
            Assert.Equal(entry.Title, loaded.Title);
            Assert.Equal(entry.Points, loaded.Points);

            Assert.True(reloaded.Remove(579967, "player", hardcore: false));
            Assert.Equal(0, reloaded.Count);
            Assert.Equal(0, new PendingUnlockQueue(path).Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DeduplicatesSameAchievementAndMode()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "pending.json");
        try
        {
            var queue = new PendingUnlockQueue(path);
            PendingUnlock entry = Entry(hardcore: false);

            Assert.True(queue.Add(entry));
            Assert.False(queue.Add(entry));
            Assert.True(queue.Add(Entry(hardcore: true)));
            Assert.Equal(2, queue.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RejectsWarningAchievements()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "pending.json");
        try
        {
            var queue = new PendingUnlockQueue(path);
            Assert.False(queue.Add(Entry(achievementId: 101000001, hardcore: false)));
            Assert.Equal(0, queue.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DoesNotQuarantineOnATransientReadFailure()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "pending.json");
        try
        {
            File.WriteAllText(path, "not json", Encoding.UTF8);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var queue = new PendingUnlockQueue(path);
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
    public void RejectsEntriesWithoutRequiredIdentity()
    {
        var queue = new PendingUnlockQueue(path: null);

        Assert.False(queue.Add(Entry(hardcore: false) with { GameId = 0 }));
        Assert.False(queue.Add(Entry(hardcore: false) with { GameHash = string.Empty }));
        Assert.False(queue.Add(Entry(hardcore: false) with { Username = string.Empty }));
        Assert.False(queue.Add(Entry(hardcore: false) with { UnlockedAtUtc = DateTimeOffset.UnixEpoch }));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void SkipsOnlyTheEntryWithAnOutOfRangeTimestamp()
    {
        string directory = CreateDirectory();
        string path = Path.Combine(directory, "pending.json");
        try
        {
            var valid = Entry(hardcore: false);
            long unlockedAt = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
            string payload = $$"""
                {"version":1,"entries":[
                  {"achievementId":1,"gameId":1009,"gameHash":"hash","username":"player","hardcore":false,"unlockedAt":{{unlockedAt}},"title":"Valid","points":1},
                  {"achievementId":2,"gameId":1009,"gameHash":"hash","username":"player","hardcore":false,"unlockedAt":99999999999999,"title":"Invalid","points":1}
                ]}
                """;
            string checksum = Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
            string wrapper = $$"""{"payload":"{{Convert.ToBase64String(Encoding.UTF8.GetBytes(payload))}}","sha256":"{{checksum}}"}""";
            File.WriteAllText(path, wrapper);

            var queue = new PendingUnlockQueue(path);

            Assert.Equal(1, queue.Count);
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".bad"));
            PendingUnlock loaded = Assert.Single(queue.Snapshot());
            Assert.Equal(1u, loaded.AchievementId);
            Assert.NotEqual(valid.AchievementId, loaded.AchievementId);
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
        string path = Path.Combine(directory, "pending.json");
        try
        {
            File.WriteAllText(
                path,
                """{"payload":"eyJlbnRyaWVzIjpbXX0=","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""",
                Encoding.UTF8);

            var queue = new PendingUnlockQueue(path);
            Assert.Equal(0, queue.Count);
            Assert.False(File.Exists(path));
            Assert.True(File.Exists(path + ".bad"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static PendingUnlock Entry(bool hardcore, uint achievementId = 579967) => new(
        achievementId,
        1009,
        "f51d8d468bb19f621777fedd3e025365",
        "player",
        hardcore,
        DateTimeOffset.UtcNow,
        "Title",
        1);

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "5do-ra-queue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
