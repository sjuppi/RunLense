using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

var gameDir = args[0];
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var file = Path.Combine(gameDir, name.Name + ".dll");
    return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
};
using (var file = File.OpenRead(typeof(RunManager).Assembly.Location))
{
    const string expected = "DDCEB87905B6096DEB7BE975922E24A53992453675DF26DF545B1C46B1826C5D";
    if (Convert.ToHexString(SHA256.HashData(file)) != expected) throw new Exception("Unexpected game version.");
}
if (typeof(RunLens.Mod).GetCustomAttribute<ModInitializerAttribute>() == null ||
    AccessTools.Field(typeof(NRun), "_state")?.FieldType != typeof(RunState) ||
    AccessTools.Field(typeof(NHoverTipSet), "_activeHoverTips")?.FieldType != typeof(Dictionary<Control, NHoverTipSet>))
    throw new Exception("Mod initializer or run-state field is incompatible.");
var target = AccessTools.Method(typeof(NHoverTipSet), nameof(NHoverTipSet.CreateAndShow),
    new[] { typeof(Control), typeof(IEnumerable<IHoverTip>), typeof(HoverTipAlignment) });
var prefix = AccessTools.Method(typeof(RunLens.Mod), "AddStats");
if (target == null || prefix == null) throw new Exception("Game integration methods not found.");
var focus = AccessTools.DeclaredMethod(typeof(NCharacterSelectButton), "OnFocus");
var postfix = AccessTools.Method(typeof(RunLens.Mod), "CharacterFocus");
if (focus == null || postfix == null) throw new Exception("Character selection integration methods not found.");
var harmony = new Harmony("local.runlens.smoke");
harmony.Patch(target, prefix: new HarmonyMethod(prefix));
harmony.Patch(focus, postfix: new HarmonyMethod(postfix));
RunLens.Capture.Install(harmony);
foreach (string name in new[] { "OnFocus", "OnUnfocus" })
{
    var method = AccessTools.DeclaredMethod(typeof(NCardRewardAlternativeButton), name)
        ?? throw new Exception("Skip hover method not found.");
    var patch = AccessTools.Method(typeof(RunLens.Mod), name == "OnFocus" ? "SkipFocus" : "SkipUnfocus");
    if (patch == null) throw new Exception("Skip hover patch not found.");
    harmony.Patch(method, postfix: new HarmonyMethod(patch));
}
if (Harmony.GetPatchInfo(target)?.Prefixes.Any(p => p.owner == "local.runlens.smoke") != true)
    throw new Exception("Run Lens did not patch the game hover target.");
if (Harmony.GetPatchInfo(focus)?.Postfixes.Any(p => p.owner == "local.runlens.smoke") != true)
    throw new Exception("Run Lens did not patch character selection.");
var gameHistory = new RunHistory
{
    SchemaVersion = 12, StartTime = 300, Ascension = 10, Win = true, WasAbandoned = false,
    Players = new() { new RunHistoryPlayer { Id = 1, Character = ModelId.Deserialize("CHARACTER.IRONCLAD") } },
    MapPointHistory = new() { new() { new MapPointHistoryEntry
    {
        Rooms = new() { new MapPointRoomHistoryEntry { RoomType = RoomType.Event, ModelId = ModelId.Deserialize("EVENT.TEST") } },
        PlayerStats = new() { new PlayerMapPointHistoryEntry { PlayerId = 1, CardChoices = new()
        {
            new CardChoiceHistoryEntry { Card = new SerializableCard { Id = ModelId.Deserialize("CARD.B") }, wasPicked = true },
            new CardChoiceHistoryEntry { Card = new SerializableCard { Id = ModelId.Deserialize("CARD.A") }, wasPicked = false },
        }, EventChoices = new() { new EventOptionHistoryEntry { Title = new LocString("events", "TEST.option") } },
            AncientChoices = new()
            {
                new AncientChoiceHistoryEntry(new LocString("relics", "TEST.title"), true),
                new AncientChoiceHistoryEntry(new LocString("relics", "OTHER.title"), false)
            } } }
    } } }
};
string gameJson = JsonSerializationUtility.ToJson(gameHistory);
var offer = new RunLens.ChoiceEvent(1, 0, 0, new[] { "CARD.A", "CARD.B" }, true, "CARD.B");
var cohort = RunLens.RunCohort.Create(10, "standard", false, false, Array.Empty<string>())
    ?? throw new Exception("Could not build smoke-test cohort.");
using (var document = System.Text.Json.JsonDocument.Parse(gameJson))
{
    var history = new RunLens.History();
    history.Add(document.RootElement, "CHARACTER.IRONCLAD", 123, cohort);
    if (!history.Events.TryGetValue(("EVENT.TEST", "events", "TEST.option"), out var count) || count.Picks != 1 || count.Wins != 1)
        throw new Exception("Real game history serializer did not round-trip event selections.");
    if (!history.AncientChoices.TryGetValue(("EVENT.TEST", "relics", "TEST.title"), out var ancientCount) ||
        ancientCount.Picks != 1 || ancientCount.Wins != 1 || history.AncientChoices.Count != 1)
        throw new Exception("Real game history serializer did not round-trip ancient selections.");
}
if (AccessTools.DeclaredMethod(typeof(NEventOptionButton), "OnFocus") == null)
    throw new Exception("Event option hover integration not found.");
var captured = new RunLens.CapturedRun(2, 300, 123, 1, "CHARACTER.IRONCLAD",
    RunLens.ChoiceData.Digest(gameJson), new[] { offer }, cohort);
if (RunLens.ChoiceData.Validate(captured, gameJson, "CHARACTER.IRONCLAD", 123, cohort).Count != 1)
    throw new Exception("Real game history serializer did not round-trip captured choice evidence.");
Console.WriteLine("Installed-assembly Harmony patch smoke test passed.");
