using System.Text.Json.Serialization;
using FiveDo.Host.M2;

namespace FiveDo.Host;

/// <summary>
/// Source-generated JSON metadata for host settings files.
/// </summary>
/// <remarks>
/// The contexts in this file keep settings and save-slot metadata trim-safe. All
/// host JSON entry points must serialize through these contexts rather than the
/// reflection-based <c>JsonSerializer</c> overloads.
/// </remarks>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(M2InputConfig))]
[JsonSerializable(typeof(DiscPatchProfile))]
[JsonSerializable(typeof(GameConfigDocument))]
[JsonSerializable(typeof(LegacyPerGameSettingsData))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for 3DO M2 diagnostics reports.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(M2DiagnosticsReport))]
internal sealed partial class M2DiagnosticsJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for save-slot sidecars.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(SaveStateSlotMetadata))]
internal sealed partial class SaveStateSlotJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for the game-library cache.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(LibraryCache))]
internal sealed partial class LibraryCacheJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for the persistent disc-health cache.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(DiscHealthCache))]
internal sealed partial class DiscHealthCacheJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for persistent library user state.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(LibraryState))]
internal sealed partial class LibraryStateJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for the optional offline library metadata overlay.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(LibraryMetadata))]
internal sealed partial class LibraryMetadataJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for the update-check cache.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(UpdateCacheEntry))]
internal sealed partial class UpdateCacheJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for the live hardware inspector snapshot.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HardwareInspectorSnapshot))]
internal sealed partial class HardwareInspectorJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for screenshot sidecars.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ScreenshotMetadata))]
internal sealed partial class ScreenshotMetadataJsonContext : JsonSerializerContext;
