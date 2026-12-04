using System.Text.Json;
using RunLens;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void Add(History h, string json, string? character = "CHARACTER.IRONCLAD", ulong account = 123)
{
    using var doc = JsonDocument.Parse(json);
    h.Add(doc.RootElement, character, account);
}

const string run = """
{
 "win":true,"was_abandoned":false,"ascension":10,"start_time":100,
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
Add(history, run);
Check(history.Loaded == 1, "eligible multiplayer run");
Check(history.Cards["CARD.A"][1].Picks == 1 && history.Cards["CARD.A"][2].Wins == 1, "act and picked outcomes");
Check(!history.Cards.ContainsKey("CARD.B"), "never mix unpicked or other player's cards");
Check(history.Relics["RELIC.A"].Picks == 1 && !history.Relics.ContainsKey("RELIC.B"), "deduplicate retained local relics");
Add(history, run.Replace("\"was_abandoned\":false", "\"was_abandoned\":true"));
Add(history, run, character: "CHARACTER.SILENT");
Add(history, run, account: 999);
Add(history, run.Replace("\"ascension\":10", "\"ascension\":9"));
Add(history, run.Replace("\"ascension\":10", "\"ascension\":11"));
Add(history, run.Replace("\"ascension\":10,", ""));
Check(history.Loaded == 1 && history.Outcomes.Count == 1 && history.Relics["RELIC.A"].Picks == 1
      && history.Cards["CARD.A"][1].Picks == 1,
    "exclude A9/A11/missing ascension, abandoned, other character and account");
const string single = """
{"win":false,"was_abandoned":false,"ascension":10,"start_time":200,
 "players":[{"id":1,"character":"CHARACTER.IRONCLAD","relics":[{"id":"RELIC.A"}]}],
 "map_point_history":[[{"player_stats":[{"player_id":1,"card_choices":[{"card":{"id":"CARD.A"},"was_picked":true}]}]}]]}
""";
Add(history, single);
Check(history.Loaded == 2 && history.Cards["CARD.A"][1].Picks == 2 && history.Cards["CARD.A"][1].Wins == 1,
    "single-player local sentinel and loss");
var aggregate = new History();
Add(aggregate, run, character: null);
Add(aggregate, single.Replace("CHARACTER.IRONCLAD", "CHARACTER.SILENT"), character: null);
Check(aggregate.Loaded == 2 && aggregate.Outcomes.Count == 2, "overall uses local player across characters");
Add(aggregate, single.Replace("\"start_time\":200", "\"start_time\":0"), character: null);
Check(aggregate.Loaded == 3 && aggregate.Outcomes.Count == 2 && aggregate.MissingTimestamp == 1, "undated run excluded from filter");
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
{"start_time":300,"ascension":10,"was_abandoned":false,"win":true,
 "players":[{"id":1,"character":"CHARACTER.IRONCLAD"}],
 "map_point_history":[[{"player_stats":[{"player_id":1,"card_choices":[
   {"card":{"id":"CARD.B"},"was_picked":true},{"card":{"id":"CARD.A"},"was_picked":false},{"card":{"id":"CARD.C"},"was_picked":false}
 ]}]}],[{"player_stats":[{"player_id":1,"card_choices":[
   {"card":{"id":"CARD.A"},"was_picked":false},{"card":{"id":"CARD.C"},"was_picked":false}
 ]}]}]]}
""";
var capture = new CapturedRun(1, 300, 123, 1, "CHARACTER.IRONCLAD", ChoiceData.Digest(evidence), new[] { picked, skipped });
var completed = ChoiceData.Validate(capture, evidence, "CHARACTER.IRONCLAD", 123);
Check(completed.Count == 2 && completed.All(c => c.Win), "matching completed history admits picked and skip events");
Check(ChoiceData.Validate(capture, evidence, "CHARACTER.SILENT", 123).Count == 0 &&
      ChoiceData.Validate(capture, evidence, "CHARACTER.IRONCLAD", 999).Count == 0,
    "captured account and character isolation");
Check(ChoiceData.Validate(capture, evidence.Replace("\"win\":true", "\"win\":false"), "CHARACTER.IRONCLAD", 123).Count == 0,
    "rollback or changed completed history cannot reuse captured outcomes");
string rollback = evidence.Replace("\"id\":\"CARD.B\"},\"was_picked\":true", "\"id\":\"CARD.B\"},\"was_picked\":false");
Check(ChoiceData.Validate(capture with { HistoryHash = ChoiceData.Digest(rollback) }, rollback, "CHARACTER.IRONCLAD", 123).Count == 1,
    "changed choice invalidates the affected event even if the run fingerprint matches");
string multiplayer = evidence.Replace("\"id\":1,\"character\"", "\"id\":123,\"character\"")
    .Replace("\"player_id\":1", "\"player_id\":123")
    .Replace("\"players\":[{\"id\":123,\"character\":\"CHARACTER.IRONCLAD\"}]",
        "\"players\":[{\"id\":123,\"character\":\"CHARACTER.IRONCLAD\"},{\"id\":456,\"character\":\"CHARACTER.IRONCLAD\"}]");
var mpCapture = capture with { Player = 123, HistoryHash = ChoiceData.Digest(multiplayer) };
Check(ChoiceData.Validate(mpCapture, multiplayer, "CHARACTER.IRONCLAD", 123).Count == 2 &&
      ChoiceData.Validate(mpCapture with { Player = 456 }, multiplayer, "CHARACTER.IRONCLAD", 123).Count == 0,
    "multiplayer uses only the local account's choices");
Check(ChoiceData.DirectoryFor("tests\\profile-a\\history", 123) != ChoiceData.DirectoryFor("tests\\profile-b\\history", 123) &&
      ChoiceData.DirectoryFor("tests\\profile-a\\history", 123) != ChoiceData.DirectoryFor("tests\\profile-a\\history", 456),
    "prospective data directories isolate profile and account");
foreach (string changed in new[] {
    evidence.Replace("\"ascension\":10", "\"ascension\":9"),
    evidence.Replace("\"ascension\":10", "\"ascension\":11"),
    evidence.Replace("\"was_abandoned\":false", "\"was_abandoned\":true") })
    Check(ChoiceData.Validate(capture with { HistoryHash = ChoiceData.Digest(changed) }, changed, "CHARACTER.IRONCLAD", 123).Count == 0,
        "A9, A11 and abandoned captured runs excluded");
Check(ChoiceData.Validate(capture with { Events = new[] { picked, picked } }, evidence, "CHARACTER.IRONCLAD", 123).Count == 0,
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
Check(!History.Load("tests\\not-an-existing-history-directory", "CHARACTER.IRONCLAD", 123).DirectoryExists, "missing profile directory");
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
    var disk = History.Load(fixture, "CHARACTER.IRONCLAD", 123);
    Check(disk.Loaded == 1 && disk.Invalid == 2, "only valid .run files count; no partial file contributions");
    Check(disk.Relics["RELIC.A"].Picks == 1, "invalid file must not add partial relic counts");
    string prospective = Path.Combine(fixture, "prospective");
    File.WriteAllText(Path.Combine(fixture, "300.run"), evidence);
    ChoiceData.Write(prospective, capture);
    ChoiceData.Write(prospective, capture);
    File.WriteAllText(Path.Combine(prospective, ".interrupted.pending"), "{");
    File.WriteAllText(Path.Combine(prospective, "300-copy.json"), JsonSerializer.Serialize(capture));
    Check(ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123).Count == 2,
        "interrupted writes and duplicate filenames do not duplicate events");
    File.WriteAllText(Path.Combine(fixture, "300.run"), evidence.Replace("\"win\":true", "\"win\":false"));
    Check(ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123).Count == 0,
        "changed final history invalidates persisted capture");
    File.Delete(Path.Combine(fixture, "300.run"));
    Check(ChoiceData.Load(prospective, fixture, "CHARACTER.IRONCLAD", 123).Count == 0,
        "uncommitted or missing history never gets an outcome");
}
finally { Directory.Delete(fixture, true); }

if (args.Length == 3)
{
    var actual = History.Load(args[0], args[1], ulong.Parse(args[2]));
    Check(actual.DirectoryExists && actual.Loaded > 0, "real local history should parse");
    Console.WriteLine($"Real local history: {actual.Loaded} eligible, {actual.Invalid} invalid, {actual.Cards.Count} cards, {actual.Relics.Count} relics.");
}
Console.WriteLine("All tests passed.");
