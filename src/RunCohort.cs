using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RunLens;

/// <summary>
/// The dimensions needed to keep observations from unlike runs separate.
/// ModifierIds are represented by a stable digest to keep cache keys and
/// sidecars compact while still requiring an exact match.
/// </summary>
public sealed record RunCohort(
    int Ascension,
    string Mode,
    bool IsCustom,
    bool IsMultiplayer,
    int ModifierCount,
    string ModifierDigest)
{
    private static readonly HashSet<string> SupportedModes = new(StringComparer.Ordinal)
    {
        "standard", "daily", "dread", "blitz"
    };

    public string FilterLabel =>
        $"Ascension A{Ascension} | mode {DisplayMode(Mode)} | " +
        $"custom rules: {(IsCustom ? "yes" : "no")} | " +
        $"{(IsMultiplayer ? "multiplayer" : "single-player")} | " +
        (ModifierCount == 0 ? "modifiers: none" : $"modifier set: {ModifierCount} ({ModifierDigest[..12]})");

    public string StableId =>
        $"{Ascension}-{Mode}-{(IsCustom ? "custom" : "normal")}-" +
        $"{(IsMultiplayer ? "multi" : "solo")}-{ModifierDigest}";

    public static RunCohort? Create(
        int ascension,
        string gameMode,
        bool isCustom,
        bool isMultiplayer,
        IEnumerable<string> modifierIds)
    {
        string canonicalMode = gameMode.Trim().ToLowerInvariant();
        int maxAscension = canonicalMode == "blitz" ? 5 : 10;
        if (ascension < 0 || ascension > maxAscension || !SupportedModes.Contains(canonicalMode))
            return null;

        string[] ids = modifierIds.Select(id => id?.Trim() ?? "")
            .ToArray();
        if (ids.Any(id => id.Length == 0))
            return null;
        Array.Sort(ids, StringComparer.Ordinal);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", ids))));
        return new RunCohort(ascension, canonicalMode, isCustom, isMultiplayer, ids.Length, digest);
    }

    /// <summary>
    /// Reads only the explicit run-cohort fields. Unknown enum values and
    /// incomplete modifier/player data are ambiguous and cannot be pooled.
    /// The game's RunHistory.IsCustomGame property defaults to false and its
    /// JSON writer omits that default value, so an absent flag means false.
    /// </summary>
    public static bool TryFromHistory(JsonElement run, out RunCohort? cohort)
    {
        cohort = null;
        if (!run.TryGetProperty("ascension", out var ascension) ||
            ascension.ValueKind != JsonValueKind.Number ||
            !ascension.TryGetInt32(out int level) || level < 0 ||
            !run.TryGetProperty("game_mode", out var mode) ||
            mode.ValueKind != JsonValueKind.String ||
            !run.TryGetProperty("players", out var players) ||
            players.ValueKind != JsonValueKind.Array || players.GetArrayLength() == 0 ||
            !run.TryGetProperty("modifiers", out var modifiers) ||
            modifiers.ValueKind != JsonValueKind.Array)
            return false;

        bool isCustom = false;
        if (run.TryGetProperty("is_custom_game", out var custom))
        {
            if (custom.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
            isCustom = custom.GetBoolean();
        }

        var ids = new List<string>();
        foreach (var modifier in modifiers.EnumerateArray())
        {
            if (modifier.ValueKind != JsonValueKind.Object ||
                !modifier.TryGetProperty("id", out var id) ||
                id.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(id.GetString()))
                return false;
            ids.Add(id.GetString()!);
        }

        cohort = Create(level, mode.GetString()!, isCustom, players.GetArrayLength() > 1, ids);
        return cohort != null;
    }

    private static string DisplayMode(string gameMode) =>
        gameMode.Length == 0 ? "unknown" : char.ToUpperInvariant(gameMode[0]) + gameMode[1..];
}
