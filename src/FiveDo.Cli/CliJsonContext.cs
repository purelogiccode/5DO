using System.Collections.Generic;
using System.Text.Json.Serialization;
using FiveDo.Host;

namespace FiveDo.Cli;

/// <summary>
/// Source-generated JSON metadata for every CLI response.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(CliErrorResult))]
[JsonSerializable(typeof(CliRunResult))]
[JsonSerializable(typeof(CliCelProfileResult))]
[JsonSerializable(typeof(CliFiqResult))]
[JsonSerializable(typeof(CliDspResult))]
[JsonSerializable(typeof(CliCheckpointResult))]
[JsonSerializable(typeof(IReadOnlyList<CliCheckpointResult>))]
[JsonSerializable(typeof(CliCycleClassResult))]
[JsonSerializable(typeof(IReadOnlyList<CliCycleClassResult>))]
[JsonSerializable(typeof(CliTimerStatResult))]
[JsonSerializable(typeof(IReadOnlyList<CliTimerStatResult>))]
[JsonSerializable(typeof(CliM2InfoResult))]
[JsonSerializable(typeof(CliM2VerifyResult))]
[JsonSerializable(typeof(CliM2RunResult))]
[JsonSerializable(typeof(CliM2StateInfoResult))]
[JsonSerializable(typeof(CliInfoResult))]
[JsonSerializable(typeof(CliGameDbResult))]
[JsonSerializable(typeof(CliDiscTracksResult))]
[JsonSerializable(typeof(CliDiscAudioResult))]
[JsonSerializable(typeof(CliDiscPlaylistResult))]
[JsonSerializable(typeof(CliDiscVerifyResult))]
[JsonSerializable(typeof(CliDiscConvertResult))]
[JsonSerializable(typeof(CliDiscPatchResult))]
[JsonSerializable(typeof(CliDiscPatchInfo))]
[JsonSerializable(typeof(CliGamePatchEntry))]
[JsonSerializable(typeof(CliGamePatchListResult))]
[JsonSerializable(typeof(CliGamePatchImportResult))]
[JsonSerializable(typeof(CliGamePatchActionResult))]
[JsonSerializable(typeof(CliGamePatchVerificationItem))]
[JsonSerializable(typeof(CliGamePatchVerifyResult))]
[JsonSerializable(typeof(CliGamePatchScanItem))]
[JsonSerializable(typeof(CliGamePatchScanResult))]
[JsonSerializable(typeof(CliLibraryVerifyResult))]
[JsonSerializable(typeof(CliLibraryCompletionResult))]
[JsonSerializable(typeof(CliLibraryNoteResult))]
[JsonSerializable(typeof(CliLibraryDataResult))]
[JsonSerializable(typeof(CliLibraryCleanResult))]
[JsonSerializable(typeof(CliLibraryListResult))]
[JsonSerializable(typeof(CliDiscDatResult))]
[JsonSerializable(typeof(CliDatTrackResult))]
[JsonSerializable(typeof(CliSettingsValidationResult))]
[JsonSerializable(typeof(CliSettingsMigrationResult))]
[JsonSerializable(typeof(CliSettingsProfilesResult))]
[JsonSerializable(typeof(IReadOnlyList<CliSettingsProfile>))]
[JsonSerializable(typeof(CliGameSettingsResult))]
[JsonSerializable(typeof(CliGameConfigPathResult))]
[JsonSerializable(typeof(CliGameSettingState))]
[JsonSerializable(typeof(IReadOnlyList<CliGameSettingState>))]
[JsonSerializable(typeof(CliMachineOptionsResult))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(CliBiosInfoResult))]
[JsonSerializable(typeof(CliBiosProfileResult))]
[JsonSerializable(typeof(CliBiosScanResult))]
[JsonSerializable(typeof(CliBiosDiscoveryResult))]
[JsonSerializable(typeof(CliBiosSelectionResult))]
[JsonSerializable(typeof(CliDoctorResult))]
[JsonSerializable(typeof(CliAudioResult))]
[JsonSerializable(typeof(CliDiagnosticsBundleResult))]
[JsonSerializable(typeof(CliAudioDevicesResult))]
[JsonSerializable(typeof(CliBenchResult))]
[JsonSerializable(typeof(CliNetplayResult))]
[JsonSerializable(typeof(CliSelfTestResult))]
[JsonSerializable(typeof(CliFsListResult))]
[JsonSerializable(typeof(CliFsExtractResult))]
[JsonSerializable(typeof(CliNvramPathResult))]
[JsonSerializable(typeof(CliNvramListResult))]
[JsonSerializable(typeof(CliNvramActionResult))]
[JsonSerializable(typeof(CliCheatListResult))]
[JsonSerializable(typeof(CliCheatActionResult))]
[JsonSerializable(typeof(CliRamSearchResult))]
[JsonSerializable(typeof(IReadOnlyList<CliRamSearchEntry>))]
[JsonSerializable(typeof(CliMemoryReadResult))]
[JsonSerializable(typeof(CliMemorySearchResult))]
[JsonSerializable(typeof(CliMemoryMatch))]
[JsonSerializable(typeof(IReadOnlyList<CliMemoryMatch>))]
[JsonSerializable(typeof(CliMovieInfoResult))]
[JsonSerializable(typeof(CliMovieActionResult))]
[JsonSerializable(typeof(CliFourDoStateResult))]
[JsonSerializable(typeof(CliUpdateResult))]
[JsonSerializable(typeof(CliUpdatePackageResult))]
[JsonSerializable(typeof(CliFfmpegResult))]
[JsonSerializable(typeof(CliCoverUpdateResult))]
[JsonSerializable(typeof(CliCoverMatchResult))]
[JsonSerializable(typeof(CliCoverMatchEntry))]
[JsonSerializable(typeof(CliCoverDownloadResult))]
[JsonSerializable(typeof(CliCoverDownloadFailure))]
[JsonSerializable(typeof(CliCoverVerifyResult))]
[JsonSerializable(typeof(CliCoverVerifyFailure))]
[JsonSerializable(typeof(CliCoverCacheResult))]
[JsonSerializable(typeof(CliMetadataLookupResult))]
[JsonSerializable(typeof(CliMetadataRecord))]
[JsonSerializable(typeof(CliMetadataMediaResult))]
[JsonSerializable(typeof(CliIpcInfoResult))]
[JsonSerializable(typeof(CliIpcTokenResult))]
internal sealed partial class CliJsonContext : JsonSerializerContext;

/// <summary>
/// Source-generated JSON metadata for host records that the CLI emits verbatim.
/// </summary>
/// <remarks>
/// This context intentionally keeps the default PascalCase property names so the
/// historical <c>state inspect</c> and <c>state slots</c> contracts do not change.
/// </remarks>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StateInfo))]
[JsonSerializable(typeof(StateDiffResult))]
[JsonSerializable(typeof(List<SaveStateSlotInfo>))]
[JsonSerializable(typeof(IReadOnlyList<SaveStateSlotInfo>))]
internal sealed partial class CliHostJsonContext : JsonSerializerContext;
