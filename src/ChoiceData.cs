using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RunLens;

public sealed record ChoiceEvent(int Act, int Floor, int Offset, string[] Cards, bool SkipAvailable, string Choice);
public sealed record CapturedRun(int Version, long Start, ulong Account, ulong Player, string Character,
    string HistoryHash, ChoiceEvent[] Events);
public sealed record CompletedChoice(ChoiceEvent Event, bool Win);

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

    public static List<CompletedChoice> Validate(CapturedRun capture, string historyJson, string character, ulong account)
    {
        var result = new List<CompletedChoice>();
        if (capture.Version != 1 || capture.Account != account || capture.Character != character ||
            capture.Start <= 0 || capture.HistoryHash != Digest(historyJson) || capture.Events == null)
            return result;
        using var doc = JsonDocument.Parse(historyJson);
        var root = doc.RootElement;
        if (!root.TryGetProperty("start_time", out var start) || start.GetInt64() != capture.Start ||
            !root.TryGetProperty("ascension", out var ascension) || ascension.GetInt32() != 10 ||
            !root.TryGetProperty("was_abandoned", out var abandoned) || abandoned.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("win", out var win) || win.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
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

    public static List<CompletedChoice> Load(string dataDirectory, string historyDirectory, string character, ulong account)
    {
        var result = new List<CompletedChoice>();
        if (!Directory.Exists(dataDirectory)) return result;
        foreach (string file in Directory.EnumerateFiles(dataDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var capture = JsonSerializer.Deserialize<CapturedRun>(File.ReadAllText(file));
                if (capture == null || Path.GetFileName(file) != capture.Start + ".json") continue;
                string path = Path.Combine(historyDirectory, capture.Start + ".run");
                if (File.Exists(path)) result.AddRange(Validate(capture, File.ReadAllText(path), character, account));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or OverflowException or KeyNotFoundException or ArgumentException) { }
        }
        return result;
    }

    public static void Write(string directory, CapturedRun capture)
    {
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, capture.Start + ".json");
        string temp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(capture), new UTF8Encoding(false));
            File.Move(temp, target, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
