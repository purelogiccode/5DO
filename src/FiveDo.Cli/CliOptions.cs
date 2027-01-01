using System;
using System.Collections.Generic;
using System.Globalization;

namespace FiveDo.Cli;

internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

internal sealed class ParsedOptions
{
    internal static readonly HashSet<string> BooleanOptions = new(StringComparer.OrdinalIgnoreCase)
        {
            "--all",
            "--allow-patched",
            "--allow-unsigned-discs",
            "--audio-hash",
            "--audio-swap",
            "--autosave-in",
            "--autosave-out",
            "--cel-profile",
            "--cheat-auto",
            "--clear",
            "--clio-timer-stats",
            "--compat",
            "--confirm",
            "--cycle-classes",
            "--disabled",
            "--dry-run",
            "--enable",
            "--fix",
            "--force",
            "--global",
            "--high-res",
            "--ignore-case",
            "--include-known",
            "--import",
            "--json",
            "--latency",
            "--list",
            "--list-locales",
            "--movie-no-state",
            "--movie-verify",
            "--mute-cd",
            "--no-files",
            "--no-game-fixes",
            "--no-game-patches",
            "--no-recursive",
            "--no-update-check",
            "--opera-dipir",
            "--opera-soft-reset",
            "--overwrite",
            "--prefer-anvil",
            "--prefetch",
            "--realtime",
            "--recursive",
            "--require-kanji",
            "--state-hash",
            "--stop-invalid",
            "--swi-comments",
            "--swi-hle",
            "--true-2x",
            "--verify",
            "--yes",
        };

    internal static readonly HashSet<string> OptionalValueOptions = new(StringComparer.OrdinalIgnoreCase)
        {
            "--write",
        };

    internal Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal bool Json { get; set; }

    internal string? Positional { get; set; }

    internal string? Get(string name)
    {
        return Values.TryGetValue(name, out var value) ? value : null;
    }

    internal int GetInt(string name, int fallback)
    {
        var value = Get(name);
        if (value is null)
        {
            return fallback;
        }

        return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? (int)uint.Parse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : int.Parse(value, CultureInfo.InvariantCulture);
    }

    internal uint? GetUInt32(string name, uint? fallback)
    {
        var value = Get(name);
        if (value is null)
        {
            return fallback;
        }

        var text = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? value[2..]
            : value;
        return uint.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
