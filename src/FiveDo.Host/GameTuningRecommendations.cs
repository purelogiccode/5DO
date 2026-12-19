using System;
using System.Collections.Generic;
using FiveDo.Core;

namespace FiveDo.Host;

/// <summary>Curated per-game machine and presentation recommendations.</summary>
/// <param name="ArmTiming">Recommended ARM timing, or null to keep the global value.</param>
/// <param name="CelTiming">Recommended CEL timing, or null to keep the global value.</param>
/// <param name="Overscan">Recommended native-pixel presentation crop, or null to keep the global value.</param>
public sealed record GameTuningRecommendation(
    ArmTimingMode? ArmTiming = null,
    CelTimingMode? CelTiming = null,
    CropInsets? Overscan = null);

/// <summary>
/// Curated per-game recommendations keyed by the 4DO eight-character game ID.
/// </summary>
/// <remarks>
/// These recommendations are intentionally narrow. They are auto-applied only when
/// <see cref="AppSettings.AutoGameFixes"/> is enabled and the game has no explicit
/// per-game profile; the Compatibility panel can also persist them as a profile.
/// Global timing defaults stay FreeDO-compatible.
/// </remarks>
public static class GameTuningRecommendations
{
    /// <summary>AutoBahn Tokio retail (Japan) 4DO game ID.</summary>
    public const string AutoBahnTokioId = "7DF1AD3E";

    /// <summary>AutoBahn Tokio demo 4DO game ID.</summary>
    public const string AutoBahnTokioDemoId = "634269C2";

    /// <summary>The Eye of Typhoon (Korea) 4DO game ID.</summary>
    public const string EyeOfTyphoonId = "F172CAB6";

    /// <summary>The Eye of Typhoon variant 4DO game ID.</summary>
    public const string EyeOfTyphoonVariantId = "52B81082";

    /// <summary>The Eye of Typhoon (Korea) (Ko) (Disc 1) 4DO game ID.</summary>
    public const string EyeOfTyphoonKoId = "11E49BBD";

    /// <summary>Super Street Fighter II Turbo (USA) 4DO game ID.</summary>
    public const string StreetFighterIIUsaId = "07C32F10";

    /// <summary>Super Street Fighter II Turbo (Europe) 4DO game ID.</summary>
    public const string StreetFighterIIEuropeId = "5282889F";

    /// <summary>Super Street Fighter II Turbo (Germany) 4DO game ID.</summary>
    public const string StreetFighterIIGermanyId = "CE57F905";

    /// <summary>Super Street Fighter II Turbo (USA, Canada) 4DO game ID.</summary>
    public const string StreetFighterIICanadaId = "DBB419FA";

    /// <summary>Super Street Fighter II X - Grand Master Challenge (Japan) 4DO game ID.</summary>
    public const string StreetFighterIIJapanId = "7340307E";

    private static readonly GameTuningRecommendation AutoBahn = new(
        ArmTiming: ArmTimingMode.Arm60Datasheet,
        CelTiming: CelTimingMode.OperaBusy);

    private static readonly GameTuningRecommendation EyeOfTyphoon = new(
        Overscan: new CropInsets(4, 0, 4, 4));

    // The CEL-busy deadline spins the CPU while the intro portraits and title logo
    // animate, stretching the visual sequence relative to the fixed DSP music. The
    // FreeDO synchronous CEL model keeps the intro in sync with its audio.
    private static readonly GameTuningRecommendation StreetFighterII = new(
        CelTiming: CelTimingMode.FreeDoCompatible);

    private static readonly Dictionary<string, GameTuningRecommendation> ById =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [AutoBahnTokioId] = AutoBahn,
            [AutoBahnTokioDemoId] = AutoBahn,
            [EyeOfTyphoonId] = EyeOfTyphoon,
            [EyeOfTyphoonVariantId] = EyeOfTyphoon,
            [EyeOfTyphoonKoId] = EyeOfTyphoon,
            [StreetFighterIIUsaId] = StreetFighterII,
            [StreetFighterIIEuropeId] = StreetFighterII,
            [StreetFighterIIGermanyId] = StreetFighterII,
            [StreetFighterIICanadaId] = StreetFighterII,
            [StreetFighterIIJapanId] = StreetFighterII,
        };

    /// <summary>Gets every curated recommendation.</summary>
    public static IReadOnlyCollection<GameTuningRecommendation> All => ById.Values;

    /// <summary>Finds the recommendation for a 4DO game ID.</summary>
    /// <param name="gameId">Game ID, case-insensitive. A full MD5 is truncated to eight characters.</param>
    /// <returns>The matching recommendation, or null when the title keeps the global values.</returns>
    public static GameTuningRecommendation? ForGameId(string? gameId)
    {
        var normalized = NormalizeGameId(gameId);
        return normalized.Length == 0 ? null : ById.GetValueOrDefault(normalized);
    }

    /// <summary>Finds the recommendation for a compatibility-catalog title.</summary>
    /// <param name="title">Catalog title, such as "AutoBahn Tokio".</param>
    /// <returns>The matching recommendation, or null when the title keeps the global values.</returns>
    public static GameTuningRecommendation? ForTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        if (title.Contains("AutoBahn Tokio", StringComparison.OrdinalIgnoreCase))
        {
            return AutoBahn;
        }

        if (title.Contains("Super Street Fighter II", StringComparison.OrdinalIgnoreCase))
        {
            return StreetFighterII;
        }

        return title.Contains("Eye of Typhoon", StringComparison.OrdinalIgnoreCase)
            ? EyeOfTyphoon
            : null;
    }

    private static string NormalizeGameId(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return string.Empty;
        }

        var normalized = gameId.Trim().ToUpperInvariant();
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }
}
