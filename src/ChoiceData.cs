using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RunLens;

public sealed record ChoiceEvent(int Act, int Floor, int Offset, string[] Cards, bool SkipAvailable, string Choice);
public sealed record CapturedRun(int Version, long Start, ulong Account, ulong Player, string Character,
    string HistoryHash, ChoiceEvent[] Events, RunCohort? Cohort = null);
public sealed record CompletedChoice(ChoiceEvent Event, bool Win);

public sealed class ChoiceLoadDiagnostics
{
    public int OtherCohort;
    public int AmbiguousCohort;
    public int Invalid;
}

public static class ChoiceData
{
    public const string Skip = "@SKIP";

    public static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static string DirectoryFor(string historyDirectory, ulong account) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RunLens",
            "profiles", Digest(Path.GetFullPath(historyDirectory).ToUpperInvariant() + "\0" + account));

    public static bool Matches(ChoiceEvent item, IReadOnlyList<(string Id, bool Picked)> history)
    {
        if (item.Act < 1 || item.Floor < 0 || item.Offset < 0 || item.Cards == null || item.Cards.Length < 2
            || item.Cards.Any(c => c == null || !c.StartsWith("CARD.", StringComparison.Ordinal))
            || item.Cards.Distinct(StringComparer.Ordinal).Count() != item.Cards.Length
            || (item.Choice == Skip ? !item.SkipAvailable : !item.Cards.Contains(item.Choice, StringComparer.Ordinal))
            || item.Offset > history.Count - item.Cards.Length)
            return false;
        var expected = item.Choice == Skip
            ? item.Cards.Select(c => (Id: c, Picked: false))
            : new[] { (Id: item.Choice, Picked: true) }.Concat(item.Cards.Where(c => c != item.Choice).Select(c => (Id: c, Picked: false)));
        return expected.SequenceEqual(history.Skip(item.Offset).Take(item.Cards.Length));
    }

    public static List<CompletedChoice> Validate(
        CapturedRun capture,
        string historyJson,
        string character,
        ulong account,
        RunCohort target)
    {
        var result = new List<CompletedChoice>();
        if (capture.Version is not (1 or 2) || capture.Account != account || capture.Character != character ||
            capture.Start <= 0 || capture.HistoryHash != Digest(historyJson) || capture.Events == null)
            return result;
        using var doc = JsonDocument.Parse(historyJson);
        var root = doc.RootElement;
        if (!root.TryGetProperty("start_time", out var start) ||
            start.ValueKind != JsonValueKind.Number || !start.TryGetInt64(out long savedStart) || savedStart != capture.Start ||
            !root.TryGetProperty("was_abandoned", out var abandoned) || abandoned.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("win", out var win) || win.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return result;
        if (!RunCohort.TryFromHistory(root, out var savedCohort) || savedCohort != target ||
            (capture.Version == 1 && savedCohort!.Ascension != 10) ||
            (capture.Version == 2 && capture.Cohort != savedCohort))
            return result;
        var players = root.GetProperty("players").EnumerateArray().ToArray();
        if (players.Count(p => p.GetProperty("id").GetUInt64() == capture.Player &&
                p.GetProperty("character").GetString() == character) != 1 ||
            (players.Length == 1 ? capture.Player != 1 && capture.Player != account : capture.Player != account))
            return result;
        var acts = root.GetProperty("map_point_history");
        var seen = new HashSet<(int, int, int)>();
        var ranges = new Dictionary<(int, int), List<(int Start, int End)>>();
        foreach (var item in capture.Events)
        {
            if (item == null || !seen.Add((item.Act, item.Floor, item.Offset))) return new();
            if (item.Cards == null || item.Offset < 0 || item.Cards.Length > int.MaxValue - item.Offset) return new();
            var key = (item.Act, item.Floor);
            if (!ranges.TryGetValue(key, out var existing)) ranges[key] = existing = new();
            int end = item.Offset + item.Cards.Length;
            if (existing.Any(r => item.Offset < r.End && r.Start < end)) return new();
            existing.Add((item.Offset, end));
            if (item.Act < 1 || item.Act > acts.GetArrayLength()) continue;
            var floors = acts[item.Act - 1];
            if (item.Floor < 0 || item.Floor >= floors.GetArrayLength()) continue;
            var stats = floors[item.Floor].GetProperty("player_stats").EnumerateArray()
                .Where(p => p.GetProperty("player_id").GetUInt64() == capture.Player).ToArray();
            if (stats.Length != 1 || !stats[0].TryGetProperty("card_choices", out var choices)) continue;
            var actual = choices.EnumerateArray().Select(c =>
                (c.GetProperty("card").GetProperty("id").GetString()!, c.GetProperty("was_picked").GetBoolean())).ToArray();
            if (Matches(item, actual)) result.Add(new CompletedChoice(item, win.GetBoolean()));
        }
        return result;
    }

    public static List<CompletedChoice> Load(
        string dataDirectory,
        string historyDirectory,
        string character,
        ulong account,
        RunCohort target,
        out ChoiceLoadDiagnostics diagnostics)
    {
        var result = new List<CompletedChoice>();
        diagnostics = new ChoiceLoadDiagnostics();
        if (!Directory.Exists(dataDirectory)) return result;
        foreach (string file in Directory.EnumerateFiles(dataDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var capture = JsonSerializer.Deserialize<CapturedRun>(File.ReadAllText(file));
                if (capture == null || capture.Events == null || capture.Start <= 0) { diagnostics.Invalid++; continue; }
                if (capture.Account != account || capture.Character != character) continue;
                bool legacy = capture.Version == 1 && Path.GetFileName(file) == capture.Start + ".json";
                bool current = capture.Version == 2 && capture.Cohort != null &&
                    Path.GetFileName(file) == capture.Start + "." + capture.Cohort.StableId + ".json";
                if (!legacy && !current)
                {
                    if (capture.Version is 1 or 2) diagnostics.AmbiguousCohort++;
                    else diagnostics.Invalid++;
                    continue;
                }
                string path = Path.Combine(historyDirectory, capture.Start + ".run");
                if (!File.Exists(path)) { diagnostics.Invalid++; continue; }
                string historyJson = File.ReadAllText(path);
                if (capture.HistoryHash != Digest(historyJson)) { diagnostics.Invalid++; continue; }
                using var doc = JsonDocument.Parse(historyJson);
                if (!RunCohort.TryFromHistory(doc.RootElement, out var savedCohort))
                {
                    diagnostics.AmbiguousCohort++;
                    continue;
                }
                if (legacy && savedCohort!.Ascension != 10) { diagnostics.Invalid++; continue; }
                if (current && capture.Cohort != savedCohort) { diagnostics.Invalid++; continue; }
                if (savedCohort != target) { diagnostics.OtherCohort++; continue; }
                var validated = Validate(capture, historyJson, character, account, target);
                if (validated.Count < capture.Events.Length)
                    diagnostics.Invalid += capture.Events.Length - validated.Count;
                result.AddRange(validated);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or OverflowException or KeyNotFoundException or ArgumentException)
            {
                diagnostics.Invalid++;
            }
        }
        return result;
    }

    public static void Write(string directory, CapturedRun capture)
    {
        if (capture.Version != 2 || capture.Cohort == null)
            throw new ArgumentException("Only cohort-tagged version 2 captures can be written.", nameof(capture));
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, capture.Start + "." + capture.Cohort.StableId + ".json");
        string temp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(capture), new UTF8Encoding(false));
            File.Move(temp, target, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
