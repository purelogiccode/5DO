using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>Result of a settings save attempt that spans settings.json and per-game config files.</summary>
/// <param name="Succeeded">Whether both stores were written.</param>
/// <param name="SettingsSaved">Whether the settings file was written.</param>
/// <param name="GameConfigsSaved">Whether all per-game files were written and kept.</param>
/// <param name="Error">A human-readable failure reason, or null on success.</param>
internal sealed record SettingsSaveResult(
    bool Succeeded,
    bool SettingsSaved,
    bool GameConfigsSaved,
    string? Error);

/// <summary>
/// Single persistence entry point for <see cref="AppSettings"/> and its sibling
/// <c>game-configs/*.json</c> files.
/// </summary>
/// <remarks>
/// Writes are rolled back in reverse order if a later file fails, so a failed save does
/// not leave the two stores partially updated during the current process. Crash recovery
/// remains deterministic because per-game files are independent:
/// <c>AppSettingsStore.Load</c> applies the per-game files as the authoritative source
/// when they are newer than a stale settings snapshot.
/// </remarks>
public static class SettingsPersistence
{
    private static readonly Lock Gate = new();

    /// <summary>Saves settings and their per-game configuration files.</summary>
    /// <param name="settings">Settings to save.</param>
    /// <param name="path">Settings path. Defaults to <see cref="AppSettingsStore.DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when both stores were written; otherwise false.</returns>
    public static bool Save(AppSettings settings, string? path = null, IAppLogger? logger = null)
    {
        return SaveWithResult(settings, path, logger: logger).Succeeded;
    }

    internal static SettingsSaveResult SaveWithResult(
        AppSettings settings,
        string? path = null,
        SecureTokenStore? tokenStore = null,
        SecureTokenStore? webApiKeyStore = null,
        bool persistGameConfigs = true,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        tokenStore ??= SecureTokenStore.Default;
        webApiKeyStore ??= SecureTokenStore.DefaultWebApiKey;
        lock (Gate)
        {
            var resolved = path ?? AppSettingsStore.DefaultPath;
            PersistSecrets(settings, resolved, tokenStore, webApiKeyStore, log);
            settings.SettingsVersion = AppSettings.CurrentVersion;
            string settingsJson = JsonSerializer.Serialize(
                settings,
                AppSettingsJsonContext.Default.AppSettings);
            GameConfigSavePlan? plan = persistGameConfigs
                ? GameConfigStore.PrepareSave(
                    settings,
                    GameConfigStore.GetDirectoryForSettingsPath(resolved),
                    log)
                : null;
            var written = new List<GameConfigChange>();
            if (plan is not null)
            {
                foreach (GameConfigChange change in plan.Changes)
                {
                    if (!GameConfigStore.WriteChange(change, log))
                    {
                        GameConfigStore.RollbackChanges(written, log);
                        return new SettingsSaveResult(
                            Succeeded: false,
                            SettingsSaved: false,
                            GameConfigsSaved: false,
                            Error: $"The per-game configuration file '{change.Path}' could not be saved.");
                    }

                    written.Add(change);
                }
            }

            if (!AtomicFile.WriteAllText(resolved, settingsJson, "settings file", log))
            {
                if (plan is not null)
                {
                    GameConfigStore.RollbackChanges(written, log);
                }

                return new SettingsSaveResult(
                    Succeeded: false,
                    SettingsSaved: false,
                    GameConfigsSaved: false,
                    Error: $"The settings file '{resolved}' could not be saved.");
            }

            if (plan is not null)
            {
                GameConfigStore.ApplyPlan(settings, plan);
            }

            return new SettingsSaveResult(true, true, true, null);
        }
    }

    private static void PersistSecrets(
        AppSettings settings,
        string resolved,
        SecureTokenStore tokenStore,
        SecureTokenStore webApiKeyStore,
        IAppLogger logger)
    {
        if (!string.IsNullOrWhiteSpace(settings.RetroAchievementsToken))
        {
            if (!tokenStore.Save(settings.RetroAchievementsToken))
            {
                logger.WithoutBugReport().Warning(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The RetroAchievements token could not be saved to {tokenStore.BackendName}; it will not persist."));
            }
        }
        else if (PathsEqual(resolved, AppSettingsStore.DefaultPath))
        {
            _ = tokenStore.Clear();
        }

        if (!string.IsNullOrWhiteSpace(settings.RetroAchievementsWebApiKey))
        {
            if (!webApiKeyStore.Save(settings.RetroAchievementsWebApiKey))
            {
                logger.WithoutBugReport().Warning(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The RetroAchievements web API key could not be saved to {webApiKeyStore.BackendName}; it will not persist."));
            }
        }
        else if (PathsEqual(resolved, AppSettingsStore.DefaultPath))
        {
            _ = webApiKeyStore.Clear();
        }
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
