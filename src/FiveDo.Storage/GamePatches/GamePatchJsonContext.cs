using System.Text.Json.Serialization;

namespace FiveDo.Storage;

/// <summary>Source-generated JSON metadata for per-game patch documents.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GamePatchDocument))]
internal sealed partial class GamePatchJsonContext : JsonSerializerContext;
