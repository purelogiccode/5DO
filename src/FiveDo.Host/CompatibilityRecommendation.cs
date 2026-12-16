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
    private CompatibilityRecommendation(
        CompatibilityInfo info,
        FixMode? fixMode,
        GameTuningRecommendation? tuning)
    {
        Info = info;
        RecommendedFixMode = fixMode;
        Tuning = tuning;
    }

    /// <summary>Gets the compatibility entry.</summary>
    public CompatibilityInfo Info { get; }

    /// <summary>Gets the curated recommendations for the current 4DO game ID, if any.</summary>
    public GameTuningRecommendation? Tuning { get; }

    /// <summary>Gets the database/automatic fix mode, or null when none applies.</summary>
    public FixMode? RecommendedFixMode { get; }

    /// <summary>Gets the recommended ARM timing, or null when the global value is fine.</summary>
    public ArmTimingMode? RecommendedArmTiming => Info.RecommendedArmTiming ?? Tuning?.ArmTiming;

    /// <summary>Gets the recommended CEL timing, or null when the global value is fine.</summary>
    public CelTimingMode? RecommendedCelTiming => Info.RecommendedCelTiming ?? Tuning?.CelTiming;

    /// <summary>Gets the recommended native-pixel presentation crop, or null when the global value is fine.</summary>
    public CropInsets? RecommendedOverscan => Info.RecommendedOverscan ?? Tuning?.Overscan;

    /// <summary>Creates a recommendation for a game.</summary>
    /// <param name="info">Compatibility entry.</param>
    /// <param name="gameId">4DO game ID used for the automatic fix lookup and curated tuning.</param>
    /// <returns>The recommendation.</returns>
    public static CompatibilityRecommendation Create(CompatibilityInfo info, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(info);
        FixMode mode = GameCompatibility.ForGameId(gameId).FixMode;
        GameTuningRecommendation? tuning = GameTuningRecommendations.ForGameId(gameId);
        return new CompatibilityRecommendation(info, mode == FixMode.None ? null : mode, tuning);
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
        bool hadProfileAtStart = profile is not null;
        CropInsets? existingOverscanAtStart = profile?.Overscan;
        GameProfile EnsureProfile()
        {
            if (profile is null)
            {
                profile = GameProfile.FromSettings(settings, gameId);
                settings.SetGameProfile(gameId, profile);
            }

            return profile;
        }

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

        var timingChanged = false;
        if (RecommendedArmTiming is { } armTiming)
        {
            GameProfile target = EnsureProfile();
            if (target.ArmTiming == armTiming)
            {
                skipped.Add("ARM timing");
            }
            else if (target.ArmTiming == ArmTimingMode.FreeDoCompatible)
            {
                target.ArmTiming = armTiming;
                applied.Add("ARM timing");
                timingChanged = true;
            }
            else
            {
                skipped.Add("ARM timing");
            }
        }

        if (RecommendedCelTiming is { } celTiming)
        {
            GameProfile target = EnsureProfile();
            if (target.CelTiming == celTiming)
            {
                skipped.Add("CEL timing");
            }
            else if (target.CelTiming == CelTimingMode.FreeDoCompatible)
            {
                target.CelTiming = celTiming;
                applied.Add("CEL timing");
                timingChanged = true;
            }
            else
            {
                skipped.Add("CEL timing");
            }
        }

        if (timingChanged && profile is not null)
        {
            profile.Profile = DetectProfile(profile);
        }

        if (RecommendedOverscan is { } overscan)
        {
            GameProfile target = EnsureProfile();
            CropInsets recommended = overscan.Clamp();
            if (hadProfileAtStart && existingOverscanAtStart is not null)
            {
                skipped.Add("overscan");
            }
            else
            {
                target.Overscan = recommended;
                applied.Add("overscan");
            }
        }

        return new CompatibilityApplyResult(applied, skipped);
    }

    private static EmulationProfile DetectProfile(GameProfile profile)
    {
        var tuning = EmulatorTuning.Default with
        {
            ArmTiming = profile.ArmTiming,
            ClioTimers = profile.ClioTimers,
            CelTiming = profile.CelTiming,
            CdromTiming = profile.CdromTiming,
            CdSpeed = profile.CdSpeed,
            ArmClock = (int)Math.Round(
                EmulatorConstants.ArmClock * profile.CpuClockMultiplier),
        };
        return EmulationProfiles.Detect(tuning);
    }
}
