using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Describes one known 3DO M2 board/set, its required MAME ROM ZIP entries, and the
/// board configuration factory that builds the matching <see cref="M2BoardConfig"/>.
/// </summary>
public sealed class M2BoardDescriptor
{
    private readonly Func<M2BoardConfig> _configFactory;

    internal M2BoardDescriptor(
        string setName,
        string displayName,
        string bootRomEntry,
        string? eepromEntry,
        string? timekeeperEntry,
        string? ymz280bEntry,
        string? parentSetName,
        Func<M2BoardConfig> configFactory)
    {
        SetName = setName;
        DisplayName = displayName;
        BootRomEntry = bootRomEntry;
        EepromEntry = eepromEntry;
        TimekeeperEntry = timekeeperEntry;
        Ymz280bEntry = ymz280bEntry;
        ParentSetName = parentSetName;
        _configFactory = configFactory;
    }

    /// <summary>Gets the MAME set name.</summary>
    public string SetName { get; }

    /// <summary>Gets the user-facing title and region/version label.</summary>
    public string DisplayName { get; }

    /// <summary>Gets the required boot ROM entry name inside the ROM ZIP.</summary>
    public string BootRomEntry { get; }

    /// <summary>Gets the optional 93C46 EEPROM entry name inside the ROM ZIP.</summary>
    public string? EepromEntry { get; }

    /// <summary>Gets the optional M48T58/Dallas timekeeper entry name inside the ROM ZIP.</summary>
    public string? TimekeeperEntry { get; }

    /// <summary>Gets the optional YMZ280B sample ROM entry name inside the ROM ZIP.</summary>
    public string? Ymz280bEntry { get; }

    /// <summary>Gets the parent set name when required entries may live in a parent ZIP.</summary>
    public string? ParentSetName { get; }

    /// <summary>Creates a new board configuration instance for this set.</summary>
    /// <returns>The board configuration.</returns>
    public M2BoardConfig CreateBoardConfig() => _configFactory();

    /// <inheritdoc />
    public override string ToString() => $"{DisplayName} ({SetName})";
}

/// <summary>
/// Catalog of supported 3DO M2 arcade and home board configurations and their ROM ZIP
/// entry layouts.
/// </summary>
public static class M2BoardCatalog
{
    private static readonly M2BoardDescriptor[] KnownBoards =
    [
        new(
            "polystar",
            "Tobe! Polystars (ver JAA)",
            "623b01.8q",
            "93c46.7k",
            timekeeperEntry: null,
            ymz280bEntry: null,
            parentSetName: null,
            M2BoardConfig.CreatePolystar),
        new(
            "totlvice",
            "Total Vice (ver EBA)",
            "623b01.8q",
            "93c46.7k",
            timekeeperEntry: null,
            ymz280bEntry: "639jaa02.bin",
            parentSetName: null,
            M2BoardConfig.CreateTotalVice),
        new(
            "totlvicu",
            "Total Vice (ver UAC)",
            "623b01.8q",
            "93c46.7k",
            timekeeperEntry: null,
            ymz280bEntry: "639jaa02.bin",
            parentSetName: "totlvice",
            M2BoardConfig.CreateTotalVice),
        new(
            "totlvica",
            "Total Vice (ver AAB)",
            "623b01.8q",
            "93c46.7k",
            timekeeperEntry: null,
            ymz280bEntry: "639jaa02.bin",
            parentSetName: "totlvice",
            M2BoardConfig.CreateTotalVice),
        new(
            "totlvicj",
            "Total Vice (ver JAD)",
            "623b01.8q",
            "93c46.7k",
            timekeeperEntry: null,
            ymz280bEntry: "639jaa02.bin",
            parentSetName: "totlvice",
            M2BoardConfig.CreateTotalVice),
        new(
            "btltryst",
            "Battle Tryst (ver JAC)",
            "636a01.8q",
            "93c46.7k",
            timekeeperEntry: "m48t58",
            ymz280bEntry: null,
            parentSetName: null,
            M2BoardConfig.CreateBattleTryst),
        new(
            "btltrysta",
            "Battle Tryst (ver JAA)",
            "636a01.8q",
            "93c46.7k",
            timekeeperEntry: "m48t58",
            ymz280bEntry: null,
            parentSetName: "btltryst",
            M2BoardConfig.CreateBattleTryst),
        new(
            "heatof11",
            "Heat of Eleven '98 (ver EAA)",
            "636a01.8q",
            "93c46.7k",
            timekeeperEntry: "dallas.5e",
            ymz280bEntry: null,
            parentSetName: null,
            M2BoardConfig.CreateHeatOfEleven),
        new(
            "evilngt",
            "Evil Night (ver UBA)",
            "636a01.8q",
            "93c46.7k",
            timekeeperEntry: "m48t58y.9n",
            ymz280bEntry: "810a03.16h",
            parentSetName: null,
            M2BoardConfig.CreateEvilNight),
        new(
            "hellngt",
            "Hell Night (ver EAA)",
            "636a01.8q",
            "93c46.7k",
            timekeeperEntry: "m48t58y.9n",
            ymz280bEntry: "810a03.16h",
            parentSetName: "evilngt",
            M2BoardConfig.CreateHellNight),
        new(
            "3do_m2",
            "3DO M2 Home FZ-35S / FZ-21S",
            "fz35_jpn.bin",
            eepromEntry: null,
            timekeeperEntry: null,
            ymz280bEntry: null,
            parentSetName: null,
            M2BoardConfig.CreateHomeFz35s),
    ];

    private static readonly Dictionary<string, M2BoardDescriptor> ByAlias = BuildAliases();

    /// <summary>Gets all supported board descriptors in display order.</summary>
    public static IReadOnlyList<M2BoardDescriptor> Boards => KnownBoards;

    /// <summary>
    /// Attempts to resolve a set name, ROM ZIP path, or friendly alias to a board descriptor.
    /// </summary>
    /// <param name="setOrPath">Set name, alias, ROM ZIP file name, or path.</param>
    /// <param name="descriptor">Resolved descriptor when found.</param>
    /// <returns><see langword="true"/> when a known board was resolved.</returns>
    public static bool TryResolve(string? setOrPath, out M2BoardDescriptor descriptor)
    {
        string key = Normalize(setOrPath);
        if (key.Length > 0 && ByAlias.TryGetValue(key, out M2BoardDescriptor? found))
        {
            descriptor = found;
            return true;
        }

        descriptor = null!;
        return false;
    }

    private static Dictionary<string, M2BoardDescriptor> BuildAliases()
    {
        var map = new Dictionary<string, M2BoardDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (M2BoardDescriptor board in KnownBoards)
        {
            map[board.SetName] = board;
            map[board.DisplayName] = board;
        }

        map["polystars"] = ResolveBoard("polystar");
        map["totalvice"] = ResolveBoard("totlvice");
        map["total vice"] = ResolveBoard("totlvice");
        map["battletryst"] = ResolveBoard("btltryst");
        map["battle tryst"] = ResolveBoard("btltryst");
        map["heatofeleven"] = ResolveBoard("heatof11");
        map["heat of eleven"] = ResolveBoard("heatof11");
        map["evilnight"] = ResolveBoard("evilngt");
        map["evil night"] = ResolveBoard("evilngt");
        map["hellnight"] = ResolveBoard("hellngt");
        map["hell night"] = ResolveBoard("hellngt");
        map["3do m2"] = ResolveBoard("3do_m2");
        map["home"] = ResolveBoard("3do_m2");
        map["fz35"] = ResolveBoard("3do_m2");
        map["fz-35s"] = ResolveBoard("3do_m2");
        map["fz35s"] = ResolveBoard("3do_m2");
        return map;
    }

    private static M2BoardDescriptor ResolveBoard(string setName)
    {
        foreach (M2BoardDescriptor board in KnownBoards)
        {
            if (string.Equals(board.SetName, setName, StringComparison.Ordinal))
            {
                return board;
            }
        }

        throw new InvalidOperationException($"Missing M2 board descriptor '{setName}'.");
    }

    private static string Normalize(string? setOrPath)
    {
        if (string.IsNullOrWhiteSpace(setOrPath))
        {
            return string.Empty;
        }

        string value = setOrPath.Trim();
        if (value.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || value.Contains(Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
        {
            value = Path.GetFileName(value);
        }

        if (value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^4];
        }

        return value.Trim().Replace("_", " ", StringComparison.Ordinal);
    }
}
