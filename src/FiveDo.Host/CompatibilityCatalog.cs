using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Input;
using FiveDo.Storage;

namespace FiveDo.Host;

/// <summary>Compatibility summary for one game.</summary>
/// <param name="Id">Stable compatibility-database slug.</param>
/// <param name="Title">Game title.</param>
/// <param name="Grade">Manual grade, 5DO reference status, or "Untested".</param>
/// <param name="Status">Sweep status (rendered, no-video, or not-loadable).</param>
/// <param name="Notes">Playability notes and known title-specific caveats.</param>
/// <param name="KnownIssues">Reference notes, or "None recorded."</param>
/// <param name="RecommendedBios">Recommended BIOS file name.</param>
/// <param name="RecommendedBiosMd5">Catalog MD5 for the recommended BIOS, or null.</param>
/// <param name="RecommendedRegion">Recommended video region, or null when unknown.</param>
/// <param name="RecommendedInputDevices">Recommended PBUS device list, or empty for joypads.</param>
/// <param name="RecommendedCelTiming">Recommended CEL timing, or null when default is fine.</param>
/// <param name="SourceUpdated">Date of the compatibility data snapshot.</param>
/// <param name="RecommendedArmTiming">Recommended ARM timing, or null when default is fine.</param>
/// <param name="RecommendedOverscan">Recommended native-pixel presentation crop, or null when default is fine.</param>
public sealed record CompatibilityInfo(
    string Id,
    string Title,
    string Grade,
    string Status,
    string Notes,
    string KnownIssues,
    string RecommendedBios,
    string? RecommendedBiosMd5,
    VideoRegion? RecommendedRegion,
    IReadOnlyList<string> RecommendedInputDevices,
    CelTimingMode? RecommendedCelTiming,
    string SourceUpdated,
    ArmTimingMode? RecommendedArmTiming = null,
    CropInsets? RecommendedOverscan = null);

/// <summary>
/// Loads the embedded compatibility sweep data and resolves a game by title or disc name.
/// </summary>
public sealed class CompatibilityCatalog
{
    private const string ResourceName = "FiveDo.Host.Data.Compatibility.json";
    private readonly Dictionary<string, CompatibilityInfo> _exact;
    private readonly List<(string Name, CompatibilityInfo Info)> _knownNames;

    private CompatibilityCatalog(
        IReadOnlyList<CompatibilityInfo> games,
        Dictionary<string, CompatibilityInfo> exact,
        List<(string Name, CompatibilityInfo Info)> knownNames)
    {
        Games = games;
        _exact = exact;
        _knownNames = knownNames;
    }

    /// <summary>Gets the embedded compatibility catalog.</summary>
    public static CompatibilityCatalog Default { get; } = LoadEmbedded();

    /// <summary>Gets every game in the catalog.</summary>
    public IReadOnlyList<CompatibilityInfo> Games { get; }

    /// <summary>Finds compatibility data by database title or disc path.</summary>
    /// <param name="gameName">Library or database title.</param>
    /// <param name="discPath">Disc path or file name.</param>
    /// <returns>The matching entry, or <see langword="null"/> when no data exists.</returns>
    public CompatibilityInfo? Find(string? gameName, string? discPath)
    {
        foreach (var candidate in Candidates(gameName, discPath))
        {
            var normalized = Normalize(candidate);
            if (normalized.Length == 0)
            {
                continue;
            }

            if (_exact.TryGetValue(normalized, out CompatibilityInfo? exact))
            {
                return exact;
            }

            foreach ((var name, CompatibilityInfo info) in _knownNames)
            {
                if (IsTitlePrefix(normalized, name))
                {
                    return info;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> Candidates(string? gameName, string? discPath)
    {
        if (!string.IsNullOrWhiteSpace(gameName))
        {
            yield return gameName;
        }

        if (!string.IsNullOrWhiteSpace(discPath))
        {
            var fileName = GetFileName(discPath);
            yield return Path.GetFileNameWithoutExtension(fileName);
            yield return fileName;
        }
    }

    private static string GetFileName(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator >= 0 ? path[(separator + 1)..] : path;
    }

    private static bool IsTitlePrefix(string query, string title)
    {
        if (query.Length < 4 || title.Length < 4)
        {
            return false;
        }

        return query.StartsWith(title + " ", StringComparison.Ordinal)
            || title.StartsWith(query + " ", StringComparison.Ordinal);
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = new StringBuilder(value.Length);
        var depth = 0;
        foreach (var character in value)
        {
            if (character is '(' or '[' or '{')
            {
                depth++;
                continue;
            }

            if (character is ')' or ']' or '}')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth == 0)
            {
                text.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
            }
        }

        return string.Join(
            ' ',
            text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static CompatibilityCatalog LoadEmbedded()
    {
        using Stream stream = typeof(CompatibilityCatalog).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded compatibility data '{ResourceName}' is missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        var sourceUpdated = root.TryGetProperty("sourceUpdated", out JsonElement updated)
            ? updated.GetString() ?? string.Empty
            : string.Empty;
        var games = new List<CompatibilityInfo>();
        var exact = new Dictionary<string, CompatibilityInfo>(StringComparer.Ordinal);
        var names = new List<(string Name, CompatibilityInfo Info)>();
        if (root.TryGetProperty("games", out JsonElement gameArray)
            && gameArray.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement game in gameArray.EnumerateArray())
            {
                CompatibilityInfo info = ParseGame(game, sourceUpdated);
                games.Add(info);
                AddName(exact, names, Normalize(info.Title), info);
                if (game.TryGetProperty("variants", out JsonElement variants)
                    && variants.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement variant in variants.EnumerateArray())
                    {
                        var disc = GetString(variant, "disc");
                        if (!string.IsNullOrWhiteSpace(disc))
                        {
                            AddName(
                                exact,
                                names,
                                Normalize(Path.GetFileNameWithoutExtension(GetFileName(disc))),
                                info);
                        }
                    }
                }
            }
        }

        return new CompatibilityCatalog(games, exact, names);
    }

    private static void AddName(
        Dictionary<string, CompatibilityInfo> exact,
        List<(string Name, CompatibilityInfo Info)> names,
        string name,
        CompatibilityInfo info)
    {
        if (name.Length == 0)
        {
            return;
        }

        exact.TryAdd(name, info);
        names.Add((name, info));
    }

    private static CompatibilityInfo ParseGame(JsonElement game, string sourceUpdated)
    {
        var id = GetString(game, "id");
        var title = GetString(game, "title");
        var status = GetString(game, "status");
        var manualGrade = GetString(game, "manualGrade");
        var manualNotes = GetString(game, "manualNotes");
        var reference = game.TryGetProperty("reference", out JsonElement referenceElement)
            && referenceElement.ValueKind == JsonValueKind.Object
            ? referenceElement
            : default;
        var referenceStatus = reference.ValueKind == JsonValueKind.Object
            ? GetString(reference, "fiveDoStatus")
            : string.Empty;
        var referenceNotes = reference.ValueKind == JsonValueKind.Object
            ? GetString(reference, "notes")
            : string.Empty;
        var referenceFiveDoNotes = reference.ValueKind == JsonValueKind.Object
            ? GetString(reference, "fiveDoNotes")
            : string.Empty;
        var grade = !string.IsNullOrWhiteSpace(manualGrade)
            ? manualGrade
            : !string.IsNullOrWhiteSpace(referenceStatus)
                ? referenceStatus
                : "Untested";
        var notes = !string.IsNullOrWhiteSpace(manualNotes)
            ? manualNotes
            : !string.IsNullOrWhiteSpace(referenceFiveDoNotes)
                ? referenceFiveDoNotes
                : "No playability notes recorded.";
        var knownIssues = !string.IsNullOrWhiteSpace(referenceNotes)
            ? referenceNotes
            : "None recorded.";
        var regions = ReadStrings(game, "regions");
        var region = RecommendRegion(regions);
        var (biosFile, biosMd5) = RecommendBios(game);
        var inputDevices = InferInputDevices(title, notes, referenceNotes);
        GameTuningRecommendation? tuning = GameTuningRecommendations.ForTitle(title);
        var celTiming = tuning?.CelTiming
            ?? (title.Contains("Jurassic Park Interactive", StringComparison.OrdinalIgnoreCase)
                ? CelTimingMode.OperaBusy
                : null);
        return new CompatibilityInfo(
            id,
            title,
            grade,
            status,
            notes,
            knownIssues,
            biosFile,
            biosMd5,
            region,
            inputDevices,
            celTiming,
            sourceUpdated,
            tuning?.ArmTiming,
            tuning?.Overscan);
    }

    private static (string File, string? Md5) RecommendBios(JsonElement game)
    {
        if (!game.TryGetProperty("variants", out JsonElement variants)
            || variants.ValueKind != JsonValueKind.Array)
        {
            return ("Automatic (region matching)", null);
        }

        var names = new List<string>();
        var missingBios = 0;
        foreach (JsonElement variant in variants.EnumerateArray())
        {
            var bios = GetString(variant, "bios");
            if (string.IsNullOrWhiteSpace(bios))
            {
                missingBios++;
                continue;
            }

            if (!names.Contains(bios, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(bios);
            }
        }

        if (names.Count == 0)
        {
            return ("Automatic (region matching)", null);
        }

        if (missingBios > 0 || names.Count > 1)
        {
            return ($"Automatic (region matching; evidence used {string.Join(", ", names)})", null);
        }

        var file = names[0];
        var md5 = BiosFileNames.ToMd5(file);
        var display = md5 is not null
            && BiosCatalog.Default.TryGet(md5, out BiosDescriptor descriptor)
            ? $"{file} ({descriptor.Name})"
            : file;
        return (display, md5);
    }

    private static VideoRegion? RecommendRegion(List<string> regions)
    {
        if (regions.Count == 0)
        {
            return null;
        }

        var hasEurope = regions.Any(
            region => region.Contains("Europe", StringComparison.OrdinalIgnoreCase));
        var hasNtsc = regions.Any(
            region => region.Contains("USA", StringComparison.OrdinalIgnoreCase)
                || region.Contains("Japan", StringComparison.OrdinalIgnoreCase)
                || region.Contains("Korea", StringComparison.OrdinalIgnoreCase));
        return hasEurope && !hasNtsc ? VideoRegion.Pal1 : VideoRegion.Ntsc;
    }

    private static string[] InferInputDevices(
        string title,
        string notes,
        string referenceNotes)
    {
        var text = $"{title} {notes} {referenceNotes}".ToLowerInvariant();
        InputDeviceType device = text.Contains("arcade cd-rom", StringComparison.Ordinal)
            || text.Contains("arcade lightgun", StringComparison.Ordinal)
            ? InputDeviceType.ArcadeLightgun
            : text.Contains("lightgun", StringComparison.Ordinal)
                || text.Contains("light gun", StringComparison.Ordinal)
                ? InputDeviceType.Lightgun
                : text.Contains("mouse", StringComparison.Ordinal)
                    ? InputDeviceType.Mouse
                    : text.Contains("flightstick", StringComparison.Ordinal)
                        || text.Contains("flight stick", StringComparison.Ordinal)
                        ? InputDeviceType.Flightstick
                        : text.Contains("trackball", StringComparison.Ordinal)
                            || text.Contains("orbatak", StringComparison.Ordinal)
                            ? InputDeviceType.OrbatakTrackball
                            : InputDeviceType.Joypad;
        if (device == InputDeviceType.Joypad)
        {
            return [];
        }

        var devices = new string[PbusEncoder.MaxControllers];
        Array.Fill(devices, nameof(InputDeviceType.Joypad));
        devices[0] = device.ToString();
        return devices;
    }

    private static List<string> ReadStrings(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out JsonElement array)
            || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>();
        foreach (JsonElement item in array.EnumerateArray())
        {
            var value = item.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                values.Add(value);
            }
        }

        return values;
    }

    private static string GetString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(property, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}
