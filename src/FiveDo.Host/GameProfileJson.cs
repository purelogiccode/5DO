using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FiveDo.Host;

/// <summary>Source-generated JSON metadata for exported game profiles.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GameProfile))]
internal sealed partial class GameProfileJsonContext : JsonSerializerContext;

/// <summary>Imports and exports per-game profiles as JSON.</summary>
public static class GameProfileJson
{
    /// <summary>Serializes a profile.</summary>
    /// <param name="profile">Profile to export.</param>
    /// <returns>Indented JSON.</returns>
    public static string Serialize(GameProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return JsonSerializer.Serialize(profile, GameProfileJsonContext.Default.GameProfile);
    }

    /// <summary>Deserializes and normalizes a profile.</summary>
    /// <param name="json">JSON text.</param>
    /// <returns>The imported profile.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="json"/> is empty.</exception>
    /// <exception cref="JsonException">Thrown when the JSON is malformed.</exception>
    public static GameProfile Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        GameProfile? profile = JsonSerializer.Deserialize(
            json,
            GameProfileJsonContext.Default.GameProfile);
        if (profile is null)
        {
            throw new JsonException("The profile JSON was empty.");
        }

        profile.Normalize();
        return profile;
    }
}
