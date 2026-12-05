using System.Text.Json;
using RunLens;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void Add(History h, string json, RunCohort cohort, string? character = "CHARACTER.IRONCLAD", ulong account = 123)
{
    using var doc = JsonDocument.Parse(json);
    h.Add(doc.RootElement, character, account, cohort);
}

var standardA10Multi = RunCohort.Create(10, "standard", false, true, Array.Empty<string>())!;
var standardA10Solo = RunCohort.Create(10, "standard", false, false, Array.Empty<string>())!;
var standardA0Solo = RunCohort.Create(0, "standard", false, false, Array.Empty<string>())!;
var standardA9Multi = RunCohort.Create(9, "standard", false, true, Array.Empty<string>())!;
var standardA11Multi = RunCohort.Create(11, "standard", false, true, Array.Empty<string>());
var dailyA10Solo = RunCohort.Create(10, "daily", false, false, Array.Empty<string>())!;
var customA10Solo = RunCohort.Create(10, "standard", true, false, Array.Empty<string>())!;
var modifiedA10Solo = RunCohort.Create(10, "standard", false, false, new[] { "MODIFIER.ONE" })!;
Check(RunCohort.Create(10, "dread", false, false, Array.Empty<string>()) != null &&
      RunCohort.Create(5, "blitz", false, false, Array.Empty<string>()) != null &&
      RunCohort.Create(6, "blitz", false, false, Array.Empty<string>()) == null &&
      RunCohort.Create(11, "standard", false, false, Array.Empty<string>()) == null,
    "available ascensions follow the installed game's standard and Blitz limits");
Check(standardA0Solo.FilterLabel.Contains("Ascension A0") && standardA0Solo.FilterLabel.Contains("mode Standard") &&
      standardA0Solo.FilterLabel.Contains("custom rules: no") &&
      standardA10Multi.FilterLabel.Contains("multiplayer"),
    "visible filter labels state ascension, mode, custom and multiplayer cohorts");

const string run = """
{
 "win":true,"was_abandoned":false,"ascension":10,"game_mode":"standard","modifiers":[],"start_time":100,
 "players":[
   {"id":123,"character":"CHARACTER.IRONCLAD","relics":[{"id":"RELIC.A"},{"id":"RELIC.A"}]},
   {"id":456,"character":"CHARACTER.IRONCLAD","relics":[{"id":"RELIC.B"}]}
 ],
 "map_point_history":[
  [{"player_stats":[
    {"player_id":123,"card_choices":[{"card":{"id":"CARD.A"},"was_picked":true},{"card":{"id":"CARD.B"},"was_picked":false}]},
    {"player_id":456,"card_choices":[{"card":{"id":"CARD.B"},"was_picked":true}]}
  ]}],
  [{"player_stats":[{"player_id":123,"card_choices":[{"card":{"id":"CARD.A"},"was_picked":true}]}]}]
 ]
}
""";
var history = new History();
Add(history, run, standardA10Multi);
Check(history.Loaded == 1, "eligible multiplayer run");
Check(history.Cards["CARD.A"][1].Picks == 1 && history.Cards["CARD.A"][2].Wins == 1, "act and picked outcomes");
Check(!history.Cards.ContainsKey("CARD.B"), "never mix unpicked or other player's cards");
Check(history.Relics["RELIC.A"].Picks == 1 && !history.Relics.ContainsKey("RELIC.B"), "deduplicate retained local relics");
const string eventRun = """
{"win":true,"was_abandoned":false,"ascension":10,"game_mode":"standard","modifiers":[],
 "players":[{"id":123,"character":"CHARACTER.IRONCLAD"},{"id":456,"character":"CHARACTER.IRONCLAD"}],
 "map_point_history":[[{"rooms":[{"room_type":"event","model_id":"EVENT.A"}],"player_stats":[
  {"player_id":123,"event_choices":[{"title":{"table":"events","key":"A.option"}},{"title":{"table":"events","key":"A.option"}}]},
  {"player_id":456,"event_choices":[{"title":{"table":"events","key":"A.other"}}]}
 ]}]]}
""";
var eventHistory = new History();
Add(eventHistory, eventRun, standardA10Multi);
Add(eventHistory, eventRun.Replace("\"win\":true", "\"win\":false"), standardA10Multi);
Add(eventHistory, eventRun.Replace("\"ascension\":10", "\"ascension\":9"), standardA10Multi);
Add(eventHistory, eventRun.Replace("\"was_abandoned\":false", "\"was_abandoned\":true"), standardA10Multi);
Add(eventHistory, eventRun.Replace("\"model_id\":\"EVENT.A\"", "\"model_id\":\"EVENT.B\""), standardA10Multi);
Add(eventHistory, eventRun.Replace("\"room_type\":\"event\",\"model_id\":\"EVENT.A\"",
    "\"room_type\":\"event\",\"model_id\":\"EVENT.A\"},{\"room_type\":\"event\",\"model_id\":\"EVENT.B\""), standardA10Multi);
Check(eventHistory.Events[("EVENT.A", "events", "A.option")].Picks == 4 &&
      eventHistory.Events[("EVENT.A", "events", "A.option")].Wins == 2 &&
      eventHistory.Events[("EVENT.B", "events", "A.option")].Picks == 2 &&
      !eventHistory.Events.ContainsKey(("EVENT.A", "events", "A.other")),
    "event selections count repeated local choices, matching event and completed cohort; ambiguous rooms are excluded");
const string ancientRun = """
{"win":true,"was_abandoned":false,"ascension":10,"game_mode":"standard","modifiers":[],
 "players":[{"id":123,"character":"CHARACTER.IRONCLAD"},{"id":456,"character":"CHARACTER.IRONCLAD"}],
 "map_point_history":[[{"rooms":[{"room_type":"event","model_id":"EVENT.ANCIENT"}],"player_stats":[
  {"player_id":123,"ancient_choice":[
   {"title":{"table":"relics","key":"A.title"},"was_chosen":true},
   {"title":{"table":"relics","key":"B.title"},"was_chosen":false},
   {"title":{"table":"relics","key":"C.title"}},
   {"title":{"table":"relics","key":"D.title"},"was_chosen":"true"}
  ]},
  {"player_id":456,"ancient_choice":[{"title":{"table":"relics","key":"B.title"},"was_chosen":true}]}
 ]}]]}
""";
var ancientHistory = new History();
Add(ancientHistory, ancientRun, standardA10Multi);
Add(ancientHistory, ancientRun.Replace("\"win\":true", "\"win\":false"), standardA10Multi);
Add(ancientHistory, ancientRun.Replace("\"ascension\":10", "\"ascension\":9"), standardA10Multi);
Add(ancientHistory, ancientRun.Replace("\"game_mode\":\"standard\"", "\"game_mode\":\"daily\""), standardA10Multi);
Add(ancientHistory, ancientRun.Replace("\"was_abandoned\":false", "\"was_abandoned\":true"), standardA10Multi);
Add(ancientHistory, ancientRun, standardA10Multi, character: "CHARACTER.SILENT");
Add(ancientHistory, ancientRun.Replace("\"room_type\":\"event\",\"model_id\":\"EVENT.ANCIENT\"",
    "\"room_type\":\"event\",\"model_id\":\"EVENT.ANCIENT\"},{\"room_type\":\"event\",\"model_id\":\"EVENT.OTHER\""), standardA10Multi);
Check(ancientHistory.AncientChoices.Count == 1 &&
      ancientHistory.AncientChoices[("EVENT.ANCIENT", "relics", "A.title")].Picks == 2 &&
      ancientHistory.AncientChoices[("EVENT.ANCIENT", "relics", "A.title")].Wins == 1 &&
      ancientHistory.Events.Count == 0,
    "ancient choices include only chosen local options from completed matching runs with unambiguous events");
Add(history, run.Replace("\"was_abandoned\":false", "\"was_abandoned\":true"), standardA10Multi);
Add(history, run, standardA10Multi, character: "CHARACTER.SILENT");
Add(history, run, standardA10Multi, account: 999);
Add(history, run.Replace("\"ascension\":10", "\"ascension\":9"), standardA10Multi);
Add(history, run.Replace("\"ascension\":10", "\"ascension\":11"), standardA10Multi);
Add(history, run.Replace("\"ascension\":10,", ""), standardA10Multi);
Check(history.Loaded == 1 && history.Outcomes.Count == 1 && history.Relics["RELIC.A"].Picks == 1
      && history.Cards["CARD.A"][1].Picks == 1,
    "exclude different ascensions, abandoned runs, other character and account");
const string single = """
{"win":false,"was_abandoned":false,"ascension":10,"game_mode":"standard","modifiers":[],"start_time":200,
 "players":[{"id":1,"character":"CHARACTER.IRONCLAD","relics":[{"id":"RELIC.A"}]}],
 "map_point_history":[[{"player_stats":[{"player_id":1,"card_choices":[{"card":{"id":"CARD.A"},"was_picked":true}]}]}]]}
""";
Add(history, single, standardA10Multi);
Check(history.Loaded == 1 && history.OtherCohort == 2 && history.AmbiguousCohort == 2,
    "A9 and solo histories stay separate; impossible A11 and missing ascension are not assigned a cohort");
var a9History = new History();
Add(a9History, run.Replace("\"ascension\":10", "\"ascension\":9"), standardA9Multi);
Check(a9History.Loaded == 1 && standardA11Multi == null,
    "A9 is supported and the installed build's unavailable A11 is rejected");
var aggregate = new History();
Add(aggregate, run, standardA10Multi, character: null);
Add(aggregate, run.Replace("CHARACTER.IRONCLAD", "CHARACTER.SILENT"), standardA10Multi, character: null);
Check(aggregate.Loaded == 2 && aggregate.Outcomes.Count == 2, "overall uses local player across characters");
Add(aggregate, run.Replace("\"start_time\":100", "\"start_time\":0"), standardA10Multi, character: null);
Check(aggregate.Loaded == 3 && aggregate.Outcomes.Count == 2 && aggregate.MissingTimestamp == 1, "undated run excluded from filter");
var ascensionIsolation = new History();
Add(ascensionIsolation, single.Replace("\"ascension\":10", "\"ascension\":0"), standardA0Solo);
Add(ascensionIsolation, single, standardA0Solo);
Check(ascensionIsolation.Loaded == 1 && ascensionIsolation.OtherCohort == 1,
    "A0 is included and A0/A10 are isolated");
var modeIsolation = new History();
Add(modeIsolation, single, standardA10Solo);
Add(modeIsolation, single.Replace("\"game_mode\":\"standard\"", "\"game_mode\":\"daily\""), standardA10Solo);
Add(modeIsolation, single.Replace("\"game_mode\":\"standard\"", "\"game_mode\":\"standard\",\"is_custom_game\":true"),
    standardA10Solo);
Add(modeIsolation, single.Replace("\"modifiers\":[]", "\"modifiers\":[{\"id\":\"MODIFIER.ONE\"}]"), standardA10Solo);
Check(modeIsolation.Loaded == 1 && modeIsolation.OtherCohort == 3,
    "daily, custom, and modifier-set history never joins standard rules");
var ambiguous = new History();
Add(ambiguous, single.Replace("\"game_mode\":\"standard\",", ""), standardA10Solo);
Add(ambiguous, single.Replace("\"modifiers\":[],", ""), standardA10Solo);
Add(ambiguous, single.Replace("\"game_mode\":\"standard\"", "\"game_mode\":\"custom\""), standardA10Solo);
Check(ambiguous.Loaded == 0 && ambiguous.AmbiguousCohort == 3,
    "missing or unsupported mode/modifier schemas are not assigned a cohort");
var recentLoss = WinFilter.Estimate(new[] { new RunOutcome(1, true), new RunOutcome(2, false) })!.Value;
var recentWin = WinFilter.Estimate(new[] { new RunOutcome(2, true), new RunOutcome(1, false) })!.Value;
Check(recentWin.Probability > recentLoss.Probability && recentWin.Runs == 2 && recentWin.Wins == 1,
    "filter orders by timestamp and weights newer result more");
Check(WinFilter.Estimate(Array.Empty<RunOutcome>()) == null, "empty estimate unavailable");
var tie1 = WinFilter.Estimate(new[] { new RunOutcome(1, true), new RunOutcome(1, false) })!.Value;
var tie2 = WinFilter.Estimate(new[] { new RunOutcome(1, false), new RunOutcome(1, true) })!.Value;
Check(tie1.Probability == tie2.Probability && Math.Abs(tie1.Probability - .5) < 1e-10, "same-time observations are order independent");
var bounded = WinFilter.Estimate(Enumerable.Range(1, 200).Select(i => new RunOutcome(i, true)))!.Value;
Check(bounded.Probability >= 0 && bounded.Probability <= 1, "bounded estimate");

var picked = new ChoiceEvent(1, 0, 0, new[] { "CARD.A", "CARD.B", "CARD.C" }, true, "CARD.B");
var skipped = new ChoiceEvent(2, 0, 0, new[] { "CARD.A", "CARD.C" }, true, ChoiceData.Skip);
Check(ChoiceData.Matches(picked, new[] { ("CARD.B", true), ("CARD.A", false), ("CARD.C", false) }),
    "picked evidence uses actual game recording order");
Check(!ChoiceData.Matches(picked, new[] { ("CARD.B", true), ("CARD.A", true), ("CARD.C", false) }),
    "multiple selections are not a single-choice event");
Check(ChoiceData.Matches(skipped, new[] { ("CARD.A", false), ("CARD.C", false) }) &&
      !ChoiceData.Matches(skipped with { Cards = new[] { "CARD.A", "CARD.A" } }, new[] { ("CARD.A", false), ("CARD.A", false) }),
    "skip evidence and distinct alternatives");
Check(!ChoiceData.Matches(skipped with { SkipAvailable = false }, new[] { ("CARD.A", false), ("CARD.C", false) }),
    "skip cannot be selected when unavailable");
var attempt = new ChoiceAttempt();
attempt.Select(skipped);
Check(attempt.CompletedPick(false) == null && attempt.FinalSkip() == skipped, "back action is pending until reward is finally skipped");
attempt = new ChoiceAttempt();
attempt.Select(picked);
Check(attempt.CompletedPick(false) == null && attempt.FinalSkip() == null && attempt.CompletedPick(true) == picked,
    "card is only captured after successful completion");
attempt.Select(picked);
Check(attempt.CompletedPick(true) == null, "multiple selections excluded");
attempt = new ChoiceAttempt();
attempt.Reroll();
attempt.Select(picked);
Check(attempt.CompletedPick(true) == picked, "post-reroll single decision can be captured");
const string evidence = """
{"start_time":300,"ascension":10,"game_mode":"standard","is_custom_game":false,"modifiers":[],"was_abandoned":false,"win":true,
 "players":[{"id":1,"character":"CHARACTER.IRONCLAD"}],
 "map_point_history":[[{"player_stats":[{"player_id":1,"card_choices":[
   {"card":{"id":"CARD.B"},"was_picked":true},{"card":{"id":"CARD.A"},"was_picked":false},{"card":{"id":"CARD.C"},"was_picked":false}
 ]}]}],[{"player_stats":[{"player_id":1,"card_choices":[
   {"card":{"id":"CARD.A"},"was_picked":false},{"card":{"id":"CARD.C"},"was_picked":false}
 ]}]}]]}
""";
var capture = new CapturedRun(1, 300, 123, 1, "CHARACTER.IRONCLAD", ChoiceData.Digest(evidence), new[] { picked, skipped });
var completed = ChoiceData.Validate(capture, evidence, "CHARACTER.IRONCLAD", 123, standardA10Solo);
Check(completed.Count == 2 && completed.All(c => c.Win), "matching completed history admits picked and skip events");
Check(ChoiceData.Validate(capture, evidence, "CHARACTER.SILENT", 123, standardA10Solo).Count == 0 &&
      ChoiceData.Validate(capture, evidence, "CHARACTER.IRONCLAD", 999, standardA10Solo).Count == 0,
    "captured account and character isolation");
Check(ChoiceData.Validate(capture, evidence.Replace("\"win\":true", "\"win\":false"), "CHARACTER.IRONCLAD", 123, standardA10Solo).Count == 0,
    "rollback or changed completed history cannot reuse captured outcomes");
string rollback = evidence.Replace("\"id\":\"CARD.B\"},\"was_picked\":true", "\"id\":\"CARD.B\"},\"was_picked\":false");
Check(ChoiceData.Validate(capture with { HistoryHash = ChoiceData.Digest(rollback) }, rollback, "CHARACTER.IRONCLAD", 123, standardA10Solo).Count == 1,
    "changed choice invalidates the affected event even if the run fingerprint matches");
string multiplayer = evidence.Replace("\"id\":1,\"character\"", "\"id\":123,\"character\"")
    .Replace("\"player_id\":1", "\"player_id\":123")
    .Replace("\"players\":[{\"id\":123,\"character\":\"CHARACTER.IRONCLAD\"}]",
        "\"players\":[{\"id\":123,\"character\":\"CHARACTER.IRONCLAD\"},{\"id\":456,\"character\":\"CHARACTER.IRONCLAD\"}]");
var mpCapture = capture with { Player = 123, HistoryHash = ChoiceData.Digest(multiplayer) };
Check(ChoiceData.Validate(mpCapture, multiplayer, "CHARACTER.IRONCLAD", 123, standardA10Multi).Count == 2 &&
      ChoiceData.Validate(mpCapture with { Player = 456 }, multiplayer, "CHARACTER.IRONCLAD", 123, standardA10Multi).Count == 0,
    "multiplayer uses only the local account's choices");
var currentCapture = capture with { Version = 2, Cohort = standardA10Solo };
Check(ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, standardA10Solo).Count == 2,
    "new cohort-tagged captures validate");
Check(ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, standardA10Multi).Count == 0 &&
      ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, dailyA10Solo).Count == 0 &&
      ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, customA10Solo).Count == 0 &&
      ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, standardA0Solo).Count == 0 &&
      ChoiceData.Validate(currentCapture, evidence, "CHARACTER.IRONCLAD", 123, modifiedA10Solo).Count == 0,
    "captured choices cannot cross ascension/mode/custom/modifier/multiplayer cohorts");
string a0Evidence = evidence.Replace("\"start_time\":300", "\"start_time\":301").Replace("\"ascension\":10", "\"ascension\":0");
var a0Capture = currentCapture with
{
    Start = 301,
    HistoryHash = ChoiceData.Digest(a0Evidence),
    Cohort = standardA0Solo
};
Check(ChoiceData.Validate(a0Capture, a0Evidence, "CHARACTER.IRONCLAD", 123, standardA0Solo).Count == 2,
    "prospective choice capture is enabled at A0");
Check(ChoiceData.DirectoryFor("tests\\profile-a\\history", 123) != ChoiceData.DirectoryFor("tests\\profile-b\\history", 123) &&
      ChoiceData.DirectoryFor("tests\\profile-a\\history", 123) != ChoiceData.DirectoryFor("tests\\profile-a\\history", 456),
    "prospective data directories isolate profile and account");
foreach (string changed in new[] {
    evidence.Replace("\"ascension\":10", "\"ascension\":9"),
    evidence.Replace("\"ascension\":10", "\"ascension\":11"),
    evidence.Replace("\"was_abandoned\":false", "\"was_abandoned\":true") })
    Check(ChoiceData.Validate(capture with { HistoryHash = ChoiceData.Digest(changed) }, changed, "CHARACTER.IRONCLAD", 123, standardA10Solo).Count == 0,
        "A9, A11 and abandoned captured runs excluded");
Check(ChoiceData.Validate(capture with { Events = new[] { picked, picked } }, evidence, "CHARACTER.IRONCLAD", 123, standardA10Solo).Count == 0,
    "duplicate captures rejected");
var fitted = ChoiceModel.Fit(completed.Concat(new[] { new CompletedChoice(picked, false) }).ToArray());
var a = fitted.Counts["CARD.A"][1];
Check(a.Offered == 2 && a.Picked == 0 && a.Passed == 2 && a.PassWins == 1, "act-level passed outcome denominators");
var b = fitted.Counts["CARD.B"][1];
Check(b.Offered == 2 && b.Picked == 2 && b.PickWins == 1, "act-level pick and win denominators");
Check(fitted.Scores["CARD.B"] > fitted.Scores["CARD.A"] && fitted.Scores.ContainsKey(ChoiceData.Skip),
    "multi-option rating learns preference and models skip");
var flipped = ChoiceModel.Fit(completed.Select(c => c with { Win = !c.Win }).Concat(new[] { new CompletedChoice(picked, true) }).ToArray());
Check(Math.Abs(flipped.Scores["CARD.B"] - fitted.Scores["CARD.B"]) < 1e-8,
    "choice rating models selections, not run outcomes");
Check(ChoiceModel.Fit(Array.Empty<CompletedChoice>()).Scores.Count == 0, "rating unavailable without samples");
var forced = ChoiceModel.Fit(new[] { new CompletedChoice(picked with { SkipAvailable = false }, true) });
Check(!forced.Scores.ContainsKey(ChoiceData.Skip), "forced choices do not create a skip alternative");
Check(!History.Load("tests\\not-an-existing-history-directory", "CHARACTER.IRONCLAD", 123, standardA10Solo).DirectoryExists,
    "missing profile directory");
Check(Math.Abs(PotionMath.StandardChance(.4f, true, false) - .525) < .00001, "elite bonus is 12.5 percentage points");
Check(PotionMath.StandardChance(-.5f, false, false) == 0 && PotionMath.StandardChance(1.2f, true, false) == 1
      && PotionMath.StandardChance(0, false, true) == 1, "clamping and force");

string fixture = Path.Combine("tests", "history-fixture");
if (Directory.Exists(fixture)) throw new Exception("Test fixture path already exists; refusing to overwrite it.");
Directory.CreateDirectory(fixture);
try
{
    File.WriteAllText(Path.Combine(fixture, "good.run"), single);
    File.WriteAllText(Path.Combine(fixture, "ignored.run.backup"), single);
    File.WriteAllText(Path.Combine(fixture, "bad.run"), "{");
    File.WriteAllText(Path.Combine(fixture, "partial.run"),
        single.Replace("\"map_point_history\":[[", "\"map_point_history\":[[null,"));
    var disk = History.Load(fixture, "CHARACTER.IRONCLAD", 123, standardA10Solo);
    Check(disk.Loaded == 1 && disk.Invalid == 2, "only valid .run files count; no partial file contributions");
    Check(disk.Relics["RELIC.A"].Picks == 1, "invalid file must not add partial relic counts");
    File.WriteAllText(Path.Combine(fixture, "event-win.run"), eventRun);
    File.WriteAllText(Path.Combine(fixture, "event-loss.run"), eventRun.Replace("\"win\":true", "\"win\":false"));
    var eventDisk = History.Load(fixture, "CHARACTER.IRONCLAD", 123, standardA10Multi);
    Check(eventDisk.Events[("EVENT.A", "events", "A.option")].Picks == 4 &&
          eventDisk.Events[("EVENT.A", "events", "A.option")].Wins == 2,
        "event selections merge across completed history files");
    File.WriteAllText(Path.Combine(fixture, "ancient-win.run"), ancientRun);
    File.WriteAllText(Path.Combine(fixture, "ancient-loss.run"), ancientRun.Replace("\"win\":true", "\"win\":false"));
    var ancientDisk = History.Load(fixture, "CHARACTER.IRONCLAD", 123, standardA10Multi);
    Check(ancientDisk.AncientChoices[("EVENT.ANCIENT", "relics", "A.title")].Picks == 2 &&
          ancientDisk.AncientChoices[("EVENT.ANCIENT", "relics", "A.title")].Wins == 1,
        "ancient selections merge across completed history files");
    string prospective = Path.Combine(fixture, "prospective");
    File.WriteAllText(Path.Combine(fixture, "300.run"), evidence);
    ChoiceData.Write(prospective, currentCapture);
    ChoiceData.Write(prospective, currentCapture);
    File.WriteAllText(Path.Combine(prospective, "300.json"), JsonSerializer.Serialize(capture));
    File.WriteAllText(Path.Combine(prospective, ".interrupted.pending"), "{");
    File.WriteAllText(Path.Combine(prospective, "300-copy.json"), JsonSerializer.Serialize(capture));
    var loadedChoices = ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123, standardA10Solo, out var diagnostics);
    Check(loadedChoices.Count == 4 && diagnostics.Invalid == 0,
        "version-1 A10 captures remain usable after cohort is verified from matching history");
    var wrongMode = ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123, dailyA10Solo, out var wrongModeDiagnostics);
    Check(wrongMode.Count == 0 && wrongModeDiagnostics.OtherCohort == 2,
        "legacy and current captures are isolated by their associated history cohort");
    File.WriteAllText(Path.Combine(fixture, "300.run"), evidence.Replace("\"win\":true", "\"win\":false"));
    Check(ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123, standardA10Solo, out _).Count == 0,
        "changed final history invalidates persisted capture");
    File.Delete(Path.Combine(fixture, "300.run"));
    Check(ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123, standardA10Solo, out _).Count == 0,
        "uncommitted or missing history never gets an outcome");
}
finally { Directory.Delete(fixture, true); }

if (args.Length == 5)
{
    var cohort = RunCohort.Create(int.Parse(args[3]), args[4], false, false, Array.Empty<string>())
        ?? throw new Exception("Unsupported requested game mode.");
    var actual = History.Load(args[0], args[1], ulong.Parse(args[2]), cohort);
    Check(actual.DirectoryExists, "real local history directory should parse");
    Console.WriteLine($"Real local history: {actual.Loaded} matching runs, {actual.OtherCohort} other cohorts, " +
        $"{actual.AmbiguousCohort} ambiguous, {actual.Invalid} unreadable.");
}
ItemTextTests.Run();
Console.WriteLine("All tests passed.");
