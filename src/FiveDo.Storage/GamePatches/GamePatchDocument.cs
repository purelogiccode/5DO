using System;
using System.Collections.Generic;

namespace FiveDo.Storage;

/// <summary>The JSON document stored for one game's in-memory patches.</summary>
/// <remarks>
/// Per-game documents live at <c>patches/&lt;gameId&gt;.json</c>. The shared
/// <c>patches/global.json</c> document holds entries that can apply to several game IDs.
/// </remarks>
public sealed class GamePatchDocument
{
    /// <summary>The current document format version.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Gets or sets the document format version.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Gets or sets the 3DO game ID, or <c>global</c> for the shared file.</summary>
    public string GameId { get; set; } = string.Empty;

    /// <summary>Gets or sets the patch entries.</summary>
    public IList<GamePatchEntry> Patches { get; set; } = new List<GamePatchEntry>();

    /// <summary>Creates an empty document for a game.</summary>
    /// <param name="gameId">Game ID, or an empty value for the shared file.</param>
    /// <returns>An empty document.</returns>
    public static GamePatchDocument Create(string? gameId)
    {
        return new GamePatchDocument
        {
            GameId = GamePatchStore.NormalizeGameId(gameId),
        };
    }
}
