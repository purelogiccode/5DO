using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using FiveDo.Core;

namespace FiveDo.Achievements;

/// <summary>A leaderboard score that still needs to reach the server.</summary>
internal sealed record PendingLeaderboardScore(
    uint LeaderboardId,
    uint GameId,
    string GameHash,
    string Username,
    int Score,
    DateTimeOffset CompletedAtUtc,
    string Title);

/// <summary>
/// Durable, atomically written queue of hardcore leaderboard scores created while the
/// server was unavailable. The queue never stores the API token.
/// </summary>
/// <remarks>
/// The payload is wrapped with a SHA-256 checksum so accidental corruption is detected
/// before a score is replayed. Files are written to a temporary sibling and moved into
/// place, and are restricted to the current user on Unix-like systems. Entries expire
/// after 30 days, matching the offline unlock queue.
/// </remarks>
internal sealed class PendingLeaderboardQueue
{
    private const int FormatVersion = 1;
    private const int MaxEntries = 500;
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private readonly IAppLogger _logger;
    private readonly Lock _gate = new();
    private readonly List<PendingLeaderboardScore> _entries = [];
    private readonly string? _path;

    public PendingLeaderboardQueue(string? path, IAppLogger? logger = null)
    {
        _logger = logger ?? NullAppLogger.Instance;
        _path = string.IsNullOrWhiteSpace(path) ? null : path;
        Load();
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    internal IReadOnlyList<PendingLeaderboardScore> Snapshot()
    {
        lock (_gate)
        {
            return [.. _entries];
        }
    }

    internal bool Add(PendingLeaderboardScore entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.LeaderboardId == 0
            || entry.GameId == 0
            || string.IsNullOrWhiteSpace(entry.GameHash)
            || string.IsNullOrWhiteSpace(entry.Username)
            || entry.CompletedAtUtc <= DateTimeOffset.UnixEpoch)
        {
            return false;
        }

        lock (_gate)
        {
            PruneLocked(DateTimeOffset.UtcNow);
            foreach (PendingLeaderboardScore existing in _entries)
            {
                if (existing.LeaderboardId == entry.LeaderboardId
                    && existing.Score == entry.Score
                    && string.Equals(existing.Username, entry.Username, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(existing.GameHash, entry.GameHash, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            _entries.Add(entry);
            PruneLocked(DateTimeOffset.UtcNow);
            if (!SaveLocked())
            {
                _entries.Remove(entry);
                return false;
            }

            return true;
        }
    }

    internal bool Remove(uint leaderboardId, string username)
    {
        return Remove(leaderboardId, username, gameHash: null, score: null);
    }

    internal bool Remove(uint leaderboardId, string username, string gameHash, int score)
    {
        return Remove(leaderboardId, username, gameHash, (int?)score);
    }

    internal bool Remove(PendingLeaderboardScore entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            int index = _entries.FindIndex(candidate =>
                candidate.LeaderboardId == entry.LeaderboardId
                && candidate.Score == entry.Score
                && string.Equals(candidate.Username, entry.Username, StringComparison.OrdinalIgnoreCase)
                && string.Equals(candidate.GameHash, entry.GameHash, StringComparison.OrdinalIgnoreCase)
                && candidate.CompletedAtUtc == entry.CompletedAtUtc);
            if (index < 0)
            {
                return false;
            }

            PendingLeaderboardScore removed = _entries[index];
            _entries.RemoveAt(index);
            if (!SaveLocked())
            {
                _entries.Insert(index, removed);
                return false;
            }

            return true;
        }
    }

    private bool Remove(uint leaderboardId, string username, string? gameHash, int? score)
    {
        lock (_gate)
        {
            int index = _entries.FindIndex(entry =>
                entry.LeaderboardId == leaderboardId
                && string.Equals(entry.Username, username, StringComparison.OrdinalIgnoreCase)
                && (gameHash is null
                    || string.Equals(entry.GameHash, gameHash, StringComparison.OrdinalIgnoreCase))
                && (score is null || entry.Score == score.Value));
            if (index < 0)
            {
                return false;
            }

            PendingLeaderboardScore removed = _entries[index];
            _entries.RemoveAt(index);
            if (!SaveLocked())
            {
                _entries.Insert(index, removed);
                return false;
            }

            return true;
        }
    }

    internal void Prune()
    {
        lock (_gate)
        {
            if (PruneLocked(DateTimeOffset.UtcNow))
            {
                _ = SaveLocked();
            }
        }
    }

    private void Load()
    {
        if (_path is null || !File.Exists(_path))
        {
            return;
        }

        try
        {
            byte[] wrapperBytes = File.ReadAllBytes(_path);
            using JsonDocument wrapper = JsonDocument.Parse(wrapperBytes);
            JsonElement root = wrapper.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("payload", out JsonElement payloadElement)
                || !root.TryGetProperty("sha256", out JsonElement checksumElement)
                || payloadElement.ValueKind != JsonValueKind.String
                || checksumElement.ValueKind != JsonValueKind.String)
            {
                Quarantine("missing payload or checksum");
                return;
            }

            byte[] payload = Convert.FromBase64String(payloadElement.GetString() ?? string.Empty);
            byte[] expected = Convert.FromHexString(checksumElement.GetString() ?? string.Empty);
            byte[] actual = SHA256.HashData(payload);
            if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            {
                Quarantine("checksum mismatch");
                return;
            }

            using JsonDocument document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("entries", out JsonElement entriesElement)
                || entriesElement.ValueKind != JsonValueKind.Array)
            {
                Quarantine("entries is missing or is not an array");
                return;
            }

            lock (_gate)
            {
                foreach (JsonElement entry in entriesElement.EnumerateArray())
                {
                    PendingLeaderboardScore? parsed = ParseEntry(entry);
                    if (parsed is not null)
                    {
                        _entries.Add(parsed);
                    }
                }

                if (PruneLocked(DateTimeOffset.UtcNow))
                {
                    _ = SaveLocked();
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A transient read failure must not rename a queue that may still be valid.
            _logger.WithoutBugReport().Warning(
                "RetroAchievements pending leaderboard queue could not be read",
                exception);
        }
        catch (Exception exception) when (exception is JsonException or FormatException
            or ArgumentException or NotSupportedException)
        {
            Quarantine(exception.Message);
        }
    }

    private static PendingLeaderboardScore? ParseEntry(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("leaderboardId", out JsonElement leaderboardElement)
            || !element.TryGetProperty("gameId", out JsonElement gameElement)
            || !element.TryGetProperty("gameHash", out JsonElement hashElement)
            || !element.TryGetProperty("username", out JsonElement usernameElement)
            || !element.TryGetProperty("score", out JsonElement scoreElement)
            || !element.TryGetProperty("completedAt", out JsonElement completedElement)
            || !element.TryGetProperty("title", out JsonElement titleElement))
        {
            return null;
        }

        if (!leaderboardElement.TryGetUInt32(out uint leaderboardId)
            || !gameElement.TryGetUInt32(out uint gameId)
            || !scoreElement.TryGetInt32(out int score)
            || !completedElement.TryGetInt64(out long completedAt))
        {
            return null;
        }

        if (hashElement.ValueKind != JsonValueKind.String
            || usernameElement.ValueKind != JsonValueKind.String
            || titleElement.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string hash = hashElement.GetString() ?? string.Empty;
        string username = usernameElement.GetString() ?? string.Empty;
        string title = titleElement.GetString() ?? string.Empty;
        if (leaderboardId == 0
            || gameId == 0
            || hash.Length == 0
            || username.Length == 0
            || completedAt <= 0
            || completedAt > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return null;
        }

        return new PendingLeaderboardScore(
            leaderboardId,
            gameId,
            hash,
            username,
            score,
            DateTimeOffset.FromUnixTimeSeconds(completedAt),
            title);
    }

    private bool PruneLocked(DateTimeOffset now)
    {
        int removed = _entries.RemoveAll(entry => now - entry.CompletedAtUtc > MaxAge);
        if (_entries.Count > MaxEntries)
        {
            _entries.Sort(static (left, right) => left.CompletedAtUtc.CompareTo(right.CompletedAtUtc));
            removed += _entries.Count - MaxEntries;
            _entries.RemoveRange(0, _entries.Count - MaxEntries);
        }

        return removed != 0;
    }

    private bool SaveLocked()
    {
        if (_path is null)
        {
            return true;
        }

        try
        {
            byte[] payload = BuildPayload();
            byte[] checksum = SHA256.HashData(payload);

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteString("payload", Convert.ToBase64String(payload));
                writer.WriteString("sha256", Convert.ToHexStringLower(checksum));
                writer.WriteEndObject();
            }

            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temporary = _path + "." + Path.GetRandomFileName() + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, stream.ToArray());
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }

                File.Move(temporary, _path, overwrite: true);
            }
            finally
            {
                try
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    _logger.Debug($"The temporary pending-leaderboard queue {temporary} could not be deleted.", cleanup);
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or NotSupportedException)
        {
            _logger.WithoutBugReport().Warning(
                $"RetroAchievements pending-leaderboard queue could not be saved to {_path}",
                exception);
            return false;
        }
    }

    private byte[] BuildPayload()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", FormatVersion);
            writer.WriteStartArray("entries");
            foreach (PendingLeaderboardScore entry in _entries)
            {
                writer.WriteStartObject();
                writer.WriteNumber("leaderboardId", entry.LeaderboardId);
                writer.WriteNumber("gameId", entry.GameId);
                writer.WriteString("gameHash", entry.GameHash);
                writer.WriteString("username", entry.Username);
                writer.WriteNumber("score", entry.Score);
                writer.WriteNumber("completedAt", entry.CompletedAtUtc.ToUnixTimeSeconds());
                writer.WriteString("title", entry.Title);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private void Quarantine(string reason)
    {
        _logger.WithoutBugReport().Warning(
            $"RetroAchievements pending-leaderboard queue at {_path} is invalid: {reason}");
        if (_path is null)
        {
            return;
        }

        try
        {
            string quarantine = _path + ".bad";
            File.Move(_path, quarantine, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Debug("RetroAchievements pending-leaderboard queue could not be quarantined", exception);
        }
    }
}
