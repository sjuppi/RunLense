using System.Globalization;

namespace RunLens;

public static class ItemText
{
    // Edit these templates and rebuild. Keep the documented placeholders and filter.
    public static readonly Dictionary<string, string> Templates = new()
    {
        ["card"] = "{filter}\nPicked/won: {picked}/{won}\nWin%: {win}\nWAR: {war}\nrating: {rating}",
        ["relic"] = "{filter}\nPicked/won: {picked}/{won}\nWin%: {win}\nWAR: {war}"
    };

    public static string Card(History data, string id, RunCohort cohort)
    {
        int picks = 0, wins = 0;
        if (data.Cards.TryGetValue(id, out var acts))
        {
            picks = acts.Values.Sum(c => c.Picks);
            wins = acts.Values.Sum(c => c.Wins);
        }

        string war = "n/a";
        if (data.Choices.Counts.TryGetValue(id, out var captured))
        {
            var comparable = captured.Values.Where(c => c.Picked > 0 && c.Passed > 0).ToArray();
            if (comparable.Length > 0)
                war = comparable.Sum(c => c.PickWins - (double)c.PassWins / c.Passed * c.Picked)
                    .ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
        }
        string rating = data.Choices.Scores.TryGetValue(id, out var score)
            ? score.ToString("0", CultureInfo.InvariantCulture) : "n/a";
        return Render("card", data, cohort, picks, wins, war, rating);
    }

    public static string Relic(History data, string id, RunCohort cohort)
    {
        data.Relics.TryGetValue(id, out var count);
        int picks = count?.Picks ?? 0;
        int wins = count?.Wins ?? 0;
        return Render("relic", data, cohort, picks, wins, "n/a", "n/a");
    }

    public static string Event(History data, string eventId, string table, string key, RunCohort cohort)
        => EventChoice(data, data.Events, eventId, table, key, cohort);

    public static string AncientChoice(History data, string eventId, string table, string key, RunCohort cohort)
        => EventChoice(data, data.AncientChoices, eventId, table, key, cohort);

    private static string EventChoice(History data, Dictionary<(string Event, string Table, string Key), Counts> counts,
        string eventId, string table, string key, RunCohort cohort)
    {
        if (!data.DirectoryExists) return $"{Filter(cohort)}\nRecorded selections: n/a\nWin%: n/a";
        counts.TryGetValue((eventId, table, key), out var count);
        int picks = count?.Picks ?? 0;
        int wins = count?.Wins ?? 0;
        return $"{Filter(cohort)}\nRecorded selections: {picks}\nWin%: {Percent(wins, picks)}";
    }

    private static string Percent(int wins, int picks) =>
        picks == 0 ? "n/a" : (100.0 * wins / picks).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    private static string Render(string kind, History data, RunCohort cohort, int picks, int wins, string war, string rating)
    {
        bool available = data.DirectoryExists;
        return Templates[kind]
            .Replace("{filter}", Filter(cohort))
            .Replace("{picked}", available ? picks.ToString(CultureInfo.InvariantCulture) : "n/a")
            .Replace("{won}", available ? wins.ToString(CultureInfo.InvariantCulture) : "n/a")
            .Replace("{win}", available ? Percent(wins, picks) : "n/a")
            .Replace("{war}", available ? war : "n/a")
            .Replace("{rating}", available ? rating : "n/a");
    }

    public static string Filter(RunCohort cohort) =>
        $"A{cohort.Ascension} | {char.ToUpperInvariant(cohort.Mode[0]) + cohort.Mode[1..]} | " +
        $"{(cohort.IsMultiplayer ? "multiplayer" : "solo")} | {(cohort.IsCustom ? "custom" : "normal")} | " +
        (cohort.ModifierCount == 0 ? "mods: none" : $"mods: {cohort.ModifierCount} ({cohort.ModifierDigest[..12]})");
}
