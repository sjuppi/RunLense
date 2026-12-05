using RunLens;
using System.Globalization;

internal static class ItemTextTests
{
    public static void Run()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            RunInvariant();
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    private static void RunInvariant()
    {
        var cohort = RunCohort.Create(10, "standard", false, false, Array.Empty<string>())!;
        const string filter = "A10 | Standard | solo | normal | mods: none";
        var failures = new List<string>();
        void Expect(string actual, string expected, string name)
        {
            if (actual != expected)
                failures.Add($"{name}: expected {expected.Replace("\n", " / ")}, got {actual.Replace("\n", " / ")}");
        }

        var empty = new History { DirectoryExists = true };
        Expect(ItemText.Card(empty, "CARD.A", cohort),
            $"{filter}\nPicked/won: 0/0\nWin%: n/a\nWAR: n/a\nrating: n/a", "empty card");
        Expect(ItemText.Relic(empty, "RELIC.A", cohort),
            $"{filter}\nPicked/won: 0/0\nWin%: n/a\nWAR: n/a", "empty relic");
        var otherCohort = RunCohort.Create(0, "daily", true, true, new[] { "MODIFIER.ONE" })!;
        string otherFilter = $"A0 | Daily | multiplayer | custom | mods: 1 ({otherCohort.ModifierDigest[..12]})";
        Expect(ItemText.Card(empty, "CARD.A", otherCohort),
            $"{otherFilter}\nPicked/won: 0/0\nWin%: n/a\nWAR: n/a\nrating: n/a", "cohort label");
        var missing = new History();
        Expect(ItemText.Card(missing, "CARD.A", cohort),
            $"{filter}\nPicked/won: n/a/n/a\nWin%: n/a\nWAR: n/a\nrating: n/a", "missing history card");
        Expect(ItemText.Relic(missing, "RELIC.A", cohort),
            $"{filter}\nPicked/won: n/a/n/a\nWin%: n/a\nWAR: n/a", "missing history relic");
        Expect(ItemText.Event(empty, "EVENT.A", "events", "A.option", cohort),
            $"{filter}\nRecorded selections: 0\nWin%: n/a", "empty event");
        Expect(ItemText.Event(missing, "EVENT.A", "events", "A.option", cohort),
            $"{filter}\nRecorded selections: n/a\nWin%: n/a", "missing history event");
        Expect(ItemText.AncientChoice(missing, "EVENT.A", "relics", "A.title", cohort),
            $"{filter}\nRecorded selections: n/a\nWin%: n/a", "missing ancient history");

        var history = new History { DirectoryExists = true };
        history.Events[("EVENT.A", "events", "A.option")] = new Counts { Picks = 4, Wins = 3 };
        Expect(ItemText.Event(history, "EVENT.A", "events", "A.option", cohort),
            $"{filter}\nRecorded selections: 4\nWin%: 75.0%", "event format");
        history.AncientChoices[("EVENT.A", "relics", "A.title")] = new Counts { Picks = 2, Wins = 1 };
        Expect(ItemText.AncientChoice(history, "EVENT.A", "relics", "A.title", cohort),
            $"{filter}\nRecorded selections: 2\nWin%: 50.0%", "ancient relic option format");
        Expect(ItemText.AncientChoice(history, "EVENT.A", "relics", "B.title", cohort),
            $"{filter}\nRecorded selections: 0\nWin%: n/a", "unselected ancient relic option");
        history.Cards["CARD.A"] = new() { [1] = new Counts { Picks = 4, Wins = 3 } };
        history.Relics["RELIC.A"] = new Counts { Picks = 3, Wins = 2 };
        history.Choices.Scores["CARD.A"] = 1020;
        history.Choices.Counts["CARD.A"] = new()
        {
            [1] = new ChoiceCount { Picked = 3, PickWins = 2, Passed = 2, PassWins = 0 },
            [2] = new ChoiceCount { Picked = 1, PickWins = 0, Passed = 2, PassWins = 1 }
        };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: +1.50\nrating: 1020", "card per-act WAR");
        history.Choices.Counts["CARD.A"][3] = new ChoiceCount { Picked = 7, PickWins = 7 };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: +1.50\nrating: 1020", "unmatched act excluded");
        Expect(ItemText.Relic(history, "RELIC.A", cohort),
            $"{filter}\nPicked/won: 3/2\nWin%: 66.7%\nWAR: n/a", "relic format");
        history.Choices.Counts["CARD.A"] = new()
        {
            [1] = new ChoiceCount { Picked = 1, PickWins = 1 },
            [2] = new ChoiceCount { Passed = 1, PassWins = 1 }
        };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: n/a\nrating: 1020", "no comparable act");
        history.Choices.Counts["CARD.A"] = new()
        {
            [1] = new ChoiceCount { Picked = 1, PickWins = 1 }
        };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: n/a\nrating: 1020", "no passes");
        history.Choices.Counts["CARD.A"] = new()
        {
            [1] = new ChoiceCount { Passed = 1, PassWins = 1 }
        };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: n/a\nrating: 1020", "no picks");
        history.Choices.Counts["CARD.A"] = new()
        {
            [1] = new ChoiceCount { Picked = 1, PickWins = 0, Passed = 1, PassWins = 1 }
        };
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: -1.00\nrating: 1020", "negative WAR");
        history.Choices.Counts["CARD.A"][1].PickWins = 1;
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: 0.00\nrating: 1020", "zero WAR");
        var choices = new[]
        {
            new CompletedChoice(new ChoiceEvent(1, 0, 0, new[] { "CARD.A", "CARD.B" }, true, "CARD.A"), false),
            new CompletedChoice(new ChoiceEvent(1, 1, 0, new[] { "CARD.A", "CARD.B" }, true, ChoiceData.Skip), true)
        };
        history.Choices = ChoiceModel.Fit(choices);
        string actualRating = history.Choices.Scores["CARD.A"].ToString("0", CultureInfo.InvariantCulture);
        Expect(ItemText.Card(history, "CARD.A", cohort),
            $"{filter}\nPicked/won: 4/3\nWin%: 75.0%\nWAR: -1.00\nrating: {actualRating}", "captured skip and independent picks");

        string cardTemplate = ItemText.Templates["card"];
        string relicTemplate = ItemText.Templates["relic"];
        try
        {
            ItemText.Templates["card"] = "{filter}\nP {picked}/{won}; W {win}; A {war}; R {rating}";
            ItemText.Templates["relic"] = "{filter}\nP {picked}/{won}; W {win}; A {war}";
            Expect(ItemText.Card(missing, "CARD.A", cohort),
                $"{filter}\nP n/a/n/a; W n/a; A n/a; R n/a", "custom card template");
            Expect(ItemText.Relic(empty, "RELIC.A", cohort),
                $"{filter}\nP 0/0; W n/a; A n/a", "custom relic template");
        }
        finally
        {
            ItemText.Templates["card"] = cardTemplate;
            ItemText.Templates["relic"] = relicTemplate;
        }

        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }
}
