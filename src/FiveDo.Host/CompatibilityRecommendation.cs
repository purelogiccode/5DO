using System;
using System.Collections.Generic;
using FiveDo.Core;

namespace FiveDo.Host;

/// <summary>The result of applying a compatibility recommendation.</summary>
/// <param name="Applied">Fields that were written.</param>
/// <param name="Skipped">Fields kept because the user already has an explicit override.</param>
public sealed record CompatibilityApplyResult(
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Skipped)
{
    /// <summary>Gets a value indicating whether at least one field was written.</summary>
    public bool AnyApplied => Applied.Count > 0;

    /// <summary>Gets a user-facing summary.</summary>
    public string Summary
    {
        get
        {
            if (Applied.Count == 0 && Skipped.Count == 0)
            {
                return "No recommended settings to apply.";
            }

            var text = Applied.Count > 0
                ? $"Applied: {string.Join(", ", Applied)}."
                : "No settings were changed.";
            if (Skipped.Count > 0)
            {
                text += $" Kept your explicit overrides: {string.Join(", ", Skipped)}.";
            }

            return text;
        }
    }
}

/// <summary>
/// Converts a <see cref="CompatibilityInfo"/> entry into profile fields and applies them
/// without replacing explicit user overrides.
/// </summary>
public sealed class CompatibilityRecommendation
{
    private CompatibilityRecommendation(CompatibilityInfo info, FixMode? fixMode)
    {
        Info = info;
        RecommendedFixMode = fixMode;
    }

    /// <summary>Gets the compatibility entry.</summary>
    public CompatibilityInfo Info { get; }

    /// <summary>Gets the database/automatic fix mode, or null when none applies.</summary>
    public FixMode? RecommendedFixMode { get; }

    /// <summary>Creates a recommendation for a game.</summary>
    /// <param name="info">Compatibility entry.</param>
    /// <param name="gameId">4DO game ID used for the automatic fix lookup.</param>
    /// <returns>The recommendation.</returns>
    public static CompatibilityRecommendation Create(CompatibilityInfo info, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(info);
        FixMode mode = GameCompatibility.ForGameId(gameId).FixMode;
        return new CompatibilityRecommendation(info, mode == FixMode.None ? null : mode);
    }

    /// <summary>Applies the recommendation to per-game overrides.</summary>
    /// <param name="settings">Settings to update.</param>
    /// <param name="gameId">4DO game ID.</param>
    /// <returns>The fields that were applied or skipped.</returns>
    /// <exception cref="ArgumentException">Thrown when the game ID is empty.</exception>
    public CompatibilityApplyResult Apply(AppSettings settings, string gameId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        var applied = new List<string>();
        var skipped = new List<string>();
        if (Info.RecommendedRegion is { } region)
        {
            if (settings.GetRegionOverride(gameId) is null)
            {
                settings.SetRegionOverride(gameId, region);
                applied.Add("region");
            }
            else
            {
                skipped.Add("region");
            }
        }

        GameProfile? profile = settings.GetGameProfile(gameId);
        if (Info.RecommendedBiosMd5 is { } biosMd5)
        {
            if (profile is not null)
            {
                if (string.IsNullOrWhiteSpace(profile.BiosMd5))
                {
                    profile.BiosMd5 = biosMd5;
                    applied.Add("BIOS");
                }
                else
                {
                    skipped.Add("BIOS");
                }
            }
            else if (settings.GetBiosOverride(gameId) is null)
            {
                settings.SetBiosOverride(gameId, biosMd5);
                applied.Add("BIOS");
            }
            else
            {
                skipped.Add("BIOS");
            }
        }

        if (Info.RecommendedInputDevices.Count > 0)
        {
            if (profile is not null)
            {
                // JSON can deserialize null despite the non-nullable annotation.
                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (profile.InputDevices is null || profile.InputDevices.Count == 0)
                {
                    profile.InputDevices = [.. Info.RecommendedInputDevices];
                    applied.Add("input devices");
                }
                else
                {
                    skipped.Add("input devices");
                }
            }
            else if (settings.GetInputDeviceOverride(gameId) is null)
            {
                settings.SetInputDeviceOverride(gameId, [.. Info.RecommendedInputDevices]);
                applied.Add("input devices");
            }
            else
            {
                skipped.Add("input devices");
            }
        }

        if (RecommendedFixMode is { } fixMode)
        {
            if (profile is not null)
            {
                if (profile.FixMode is null)
                {
                    profile.FixMode = fixMode;
                    applied.Add("fix mode");
                }
                else
                {
                    skipped.Add("fix mode");
                }
            }
            else if (settings.GetFixModeOverride(gameId) is null)
            {
                settings.SetFixModeOverride(gameId, fixMode);
                applied.Add("fix mode");
            }
            else
            {
                skipped.Add("fix mode");
            }
        }

        if (Info.RecommendedCelTiming is { } celTiming)
        {
            if (profile is null)
            {
                profile = GameProfile.FromSettings(settings, gameId);
                profile.CelTiming = celTiming;
                settings.SetGameProfile(gameId, profile);
                applied.Add("CEL timing");
            }
            else
            {
                skipped.Add("CEL timing");
            }
        }

        return new CompatibilityApplyResult(applied, skipped);
    }
}
