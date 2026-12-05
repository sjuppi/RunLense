using System.Text.Json;

namespace RunLens;

public sealed class Counts
{
    public int Picks;
    public int Wins;
}

public sealed class History
{
    public readonly Dictionary<string, Dictionary<int, Counts>> Cards = new();
    public readonly Dictionary<string, Counts> Relics = new();
    public readonly Dictionary<(string Event, string Table, string Key), Counts> Events = new();
    public readonly Dictionary<(string Event, string Table, string Key), Counts> AncientChoices = new();
    public readonly List<RunOutcome> Outcomes = new();
    public int Loaded;
    public int Invalid;
    public int MissingTimestamp;
    public int OtherCohort;
    public int AmbiguousCohort;
    public bool DirectoryExists;
    public RunCohort? Cohort;
    public ChoiceModel Choices = new();
    public ChoiceLoadDiagnostics ChoiceDiagnostics = new();

    public static History Load(string directory, string? character, ulong accountId, RunCohort cohort)
    {
        var result = new History();
        result.Cohort = cohort;
        if (!Directory.Exists(directory)) return result;
        result.DirectoryExists = true;
        foreach (var path in Directory.EnumerateFiles(directory, "*.run", SearchOption.TopDirectoryOnly))
        {
            if (!string.Equals(Path.GetExtension(path), ".run", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var one = new History();
                one.Add(doc.RootElement, character, accountId, cohort);
                result.Merge(one);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or OverflowException)
            {
                result.Invalid++;
            }
        }
        return result;
    }

    private void Merge(History other)
    {
        Loaded += other.Loaded;
        MissingTimestamp += other.MissingTimestamp;
        OtherCohort += other.OtherCohort;
        AmbiguousCohort += other.AmbiguousCohort;
        Outcomes.AddRange(other.Outcomes);
        foreach (var (id, count) in other.Relics)
            MergeCount(Relics, id, count);
        foreach (var (id, count) in other.Events)
            MergeCount(Events, id, count);
        foreach (var (id, count) in other.AncientChoices)
            MergeCount(AncientChoices, id, count);
        foreach (var (id, acts) in other.Cards)
        {
            if (!Cards.TryGetValue(id, out var existing)) Cards[id] = existing = new();
            foreach (var (act, count) in acts) MergeCount(existing, act, count);
        }
    }

    private static void MergeCount<TKey>(Dictionary<TKey, Counts> dict, TKey key, Counts count) where TKey : notnull
    {
        if (!dict.TryGetValue(key, out var existing)) dict[key] = existing = new();
        existing.Picks += count.Picks;
        existing.Wins += count.Wins;
    }

    public void Add(JsonElement run, string? character, ulong accountId, RunCohort cohort)
    {
        if (!run.TryGetProperty("win", out var w) || w.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !run.TryGetProperty("was_abandoned", out var abandoned)
            || abandoned.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !run.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            throw new JsonException("Missing outcome or players");
        if (abandoned.GetBoolean()) return;
        var list = players.EnumerateArray().ToArray();
        var local = list.Where(p => p.TryGetProperty("id", out var id)
            && id.TryGetUInt64(out var n)
            && (list.Length == 1 ? n == 1 || n == accountId : n == accountId)
            && p.TryGetProperty("character", out var c) && c.ValueKind == JsonValueKind.String
            && (character == null || c.GetString() == character)).ToArray();
        if (local.Length != 1) return;
        if (!RunCohort.TryFromHistory(run, out var savedCohort))
        {
            AmbiguousCohort++;
            return;
        }
        if (savedCohort != cohort)
        {
            OtherCohort++;
            return;
        }
        bool win = w.GetBoolean();
        if (run.TryGetProperty("start_time", out var start) && start.ValueKind == JsonValueKind.Number
            && start.TryGetInt64(out long timestamp) && timestamp > 0)
            Outcomes.Add(new RunOutcome(timestamp, win));
        else
            MissingTimestamp++;
        var player = local[0];
        ulong playerId = player.GetProperty("id").GetUInt64();
        if (player.TryGetProperty("relics", out var relics) && relics.ValueKind == JsonValueKind.Array)
        {
            foreach (string id in relics.EnumerateArray().Select(Id).Where(x => x != null).Distinct()!)
                AddCount(Relics, id, win);
        }
        if (run.TryGetProperty("map_point_history", out var acts) && acts.ValueKind == JsonValueKind.Array)
        {
            int act = 0;
            foreach (var floors in acts.EnumerateArray())
            {
                act++;
                if (floors.ValueKind != JsonValueKind.Array) continue;
                foreach (var floor in floors.EnumerateArray())
                {
                    if (!floor.TryGetProperty("player_stats", out var stats) || stats.ValueKind != JsonValueKind.Array) continue;
                    string? eventId = EventId(floor);
                    foreach (var stat in stats.EnumerateArray())
                    {
                        if (!stat.TryGetProperty("player_id", out var p) || !p.TryGetUInt64(out var n) || n != playerId) continue;
                        if (eventId != null && stat.TryGetProperty("event_choices", out var events) && events.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var choice in events.EnumerateArray())
                                AddEventChoice(Events, eventId, choice, win);
                        }
                        if (eventId != null && stat.TryGetProperty("ancient_choice", out var ancient) && ancient.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var choice in ancient.EnumerateArray())
                            {
                                if (choice.ValueKind == JsonValueKind.Object &&
                                    choice.TryGetProperty("was_chosen", out var chosen) && chosen.ValueKind == JsonValueKind.True)
                                    AddEventChoice(AncientChoices, eventId, choice, win);
                            }
                        }
                        if (!stat.TryGetProperty("card_choices", out var choices) || choices.ValueKind != JsonValueKind.Array) continue;
                        foreach (var choice in choices.EnumerateArray())
                        {
                            if (!choice.TryGetProperty("was_picked", out var picked) || picked.ValueKind != JsonValueKind.True
                                || !choice.TryGetProperty("card", out var card)) continue;
                            string? id = Id(card);
                            if (id == null) continue;
                            if (!Cards.TryGetValue(id, out var byAct)) Cards[id] = byAct = new();
                            AddCount(byAct, act, win);
                        }
                    }
                }
            }
        }
        Loaded++;
    }

    private static void AddEventChoice(Dictionary<(string Event, string Table, string Key), Counts> counts,
        string eventId, JsonElement choice, bool win)
    {
        if (choice.ValueKind != JsonValueKind.Object ||
            !choice.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.Object ||
            !title.TryGetProperty("table", out var table) || table.ValueKind != JsonValueKind.String ||
            !title.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String) return;
        string? tableName = table.GetString(), keyName = key.GetString();
        if (string.IsNullOrEmpty(tableName) || string.IsNullOrEmpty(keyName)) return;
        AddCount(counts, (eventId, tableName, keyName), win);
    }

    private static string? EventId(JsonElement floor)
    {
        if (!floor.TryGetProperty("rooms", out var rooms) || rooms.ValueKind != JsonValueKind.Array) return null;
        var ids = rooms.EnumerateArray()
            .Where(room => room.ValueKind == JsonValueKind.Object
                && room.TryGetProperty("room_type", out var type) && type.ValueKind == JsonValueKind.String
                && string.Equals(type.GetString(), "event", StringComparison.OrdinalIgnoreCase))
            .Select(room => room.TryGetProperty("model_id", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString() : null).ToArray();
        return ids.Length == 1 && !string.IsNullOrEmpty(ids[0]) ? ids[0] : null;
    }

    private static string? Id(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString() : null;

    private static void AddCount<TKey>(Dictionary<TKey, Counts> dict, TKey key, bool win) where TKey : notnull
    {
        if (!dict.TryGetValue(key, out var count)) dict[key] = count = new Counts();
        count.Picks++;
        if (win) count.Wins++;
    }
}
