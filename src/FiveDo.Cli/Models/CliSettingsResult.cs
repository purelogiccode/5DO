using System.Collections.Generic;

namespace FiveDo.Cli;

internal sealed record CliSettingsValidationResult(
    bool Ok,
    string Path,
    bool Exists,
    bool Valid,
    int Version,
    string? Error);

internal sealed record CliSettingsMigrationResult(
    bool Ok,
    string Path,
    int FromVersion,
    int ToVersion,
    bool Changed);

internal sealed record CliSettingsProfile(string Name, string Path, int Version);

internal sealed record CliSettingsProfilesResult(
    bool Ok,
    string Directory,
    IReadOnlyList<CliSettingsProfile> Profiles);

internal sealed record CliMachineOptionResult(
    string Key,
    string Cli,
    string Settings,
    string Profile,
    string Default,
    string Range,
    bool RecordedInState,
    string Description);

internal sealed record CliMachineOptionsResult(
    bool Ok,
    IReadOnlyList<CliMachineOptionResult> Options);

internal sealed record CliGameSettingState(
    string Key,
    string Global,
    string? Override,
    string Effective);

internal sealed record CliGameSettingsResult(
    bool Ok,
    string GameId,
    string Path,
    IReadOnlyList<CliGameSettingState> Settings);

internal sealed record CliGameConfigPathResult(
    bool Ok,
    string GameId,
    string SettingsPath,
    string ConfigPath,
    bool Exists);
