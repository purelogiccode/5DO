using System;
using System.Collections.Generic;

namespace FiveDo.M2.Benchmarks;

internal sealed class M2BenchmarkInputProfile
{
    private readonly Func<M2InputState, ulong, M2InputState> _evaluate;

    private M2BenchmarkInputProfile(string name, string setName, Func<M2InputState, ulong, M2InputState> evaluate)
    {
        Name = name;
        SetName = setName;
        _evaluate = evaluate;
    }

    public string Name { get; }

    public string SetName { get; }

    public M2InputState Evaluate(M2InputState baseInput, ulong milliseconds) => _evaluate(baseInput, milliseconds);

    public static IReadOnlyList<M2BenchmarkInputProfile> All { get; } =
    [
        new("polystar-gameplay", "polystar", PolystarGameplay),
        new("totlvice-gameplay", "totlvice", TotalViceGameplay),
        new("btltryst-gameplay", "btltryst", BattleTrystGameplay),
        new("heatof11-gameplay", "heatof11", HeatOfElevenGameplay),
        new("heatof11-japan", "heatof11", HeatOfElevenJapan),
        new("evilngt-gameplay", "evilngt", EvilNightGameplay),
        new("hellngt-gameplay", "hellngt", HellNightGameplay),
    ];

    public static M2BenchmarkInputProfile? Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || string.Equals(name, "none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (M2BenchmarkInputProfile profile in All)
        {
            if (string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return profile;
            }
        }

        var names = new List<string>(All.Count);
        foreach (M2BenchmarkInputProfile profile in All)
        {
            names.Add(profile.Name);
        }

        throw new ArgumentException(
            $"Unknown M2 input profile '{name}'. Known profiles: none, {string.Join(", ", names)}.");
    }

    private static M2InputState PolystarGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 16_000 and < 16_300;
        bool start = ms is >= 17_000 and < 17_300;
        bool button = ms is >= 24_000 and < 24_300;
        bool stick = ms is >= 40_000 and < 41_000;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                StickX = stick ? (sbyte)1 : baseInput.Player1.StickX,
                Buttons = button ? (ushort)1 : baseInput.Player1.Buttons,
            },
        };
    }

    private static M2InputState BattleTrystGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 17_000 and < 17_300;
        bool start = ms is (>= 18_000 and < 18_300)
            or (>= 20_000 and < 20_300)
            or (>= 21_500 and < 21_800)
            or (>= 23_000 and < 23_300);
        bool button = ms is (>= 20_500 and < 21_000) or (>= 22_000 and < 22_500);
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                Buttons = button ? (ushort)1 : (ushort)0,
            },
        };
    }

    private static M2InputState TotalViceGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 16_000 and < 16_300;
        bool start = ms is (>= 17_000 and < 17_300) or (>= 28_000 and < 28_300);
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
        };
    }

    private static M2InputState HeatOfElevenGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool buttonA = ms is >= 27_000 and < 27_200;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                Buttons = buttonA ? (ushort)1 : (ushort)0,
            },
        };
    }

    private static M2InputState HeatOfElevenJapan(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool down = ms >= 26_000 && ms < 27_400 && ((ms - 26_000) % 200) < 100;
        bool right = ms >= 27_400 && ms < 27_800 && ((ms - 27_400) % 200) < 100;
        bool buttonA = ms is >= 28_000 and < 28_200;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                StickY = down ? (sbyte)1 : (sbyte)0,
                StickX = right ? (sbyte)1 : (sbyte)0,
                Buttons = buttonA ? (ushort)1 : (ushort)0,
            },
        };
    }

    private static M2InputState EvilNightGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool trigger = ms >= 44_000 && ((ms - 44_000) % 500) < 100;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                GunX = 320,
                GunY = 120,
                Trigger = trigger,
            },
        };
    }

    private static M2InputState HellNightGameplay(M2InputState baseInput, ulong ms)
    {
        bool coin = ms is >= 24_000 and < 24_200;
        bool start = ms is >= 25_000 and < 25_200;
        bool trigger = ms >= 44_000 && ((ms - 44_000) % 500) < 100;
        return baseInput with
        {
            CoinMask = coin ? (byte)1 : (byte)0,
            StartMask = start ? (byte)1 : (byte)0,
            Player1 = baseInput.Player1 with
            {
                GunX = 256,
                GunY = 192,
                Trigger = trigger,
            },
        };
    }
}

internal readonly record struct M2InputSegment(ulong EndTick, M2InputState State);

internal static class M2BenchmarkInputTimeline
{
    private static readonly ulong TicksPerMillisecond = M2Timing.TicksPerSecond / 1000;

    public static IReadOnlyList<M2InputSegment> Build(
        M2BenchmarkInputProfile profile,
        M2InputState baseInput,
        ulong startTick,
        ulong endTick)
    {
        if (endTick <= startTick)
        {
            return [];
        }

        var segments = new List<M2InputSegment>();
        ulong startMs = startTick / TicksPerMillisecond;
        M2InputState current = profile.Evaluate(baseInput, startMs);
        for (ulong ms = startMs + 1; ; ms++)
        {
            ulong boundary = checked(ms * TicksPerMillisecond);
            if (boundary >= endTick)
            {
                break;
            }

            M2InputState state = profile.Evaluate(baseInput, ms);
            if (!state.Equals(current))
            {
                segments.Add(new M2InputSegment(boundary, current));
                current = state;
            }
        }

        segments.Add(new M2InputSegment(endTick, current));
        return segments;
    }
}
