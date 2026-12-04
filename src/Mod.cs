using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace RunLens;

[ModInitializer(nameof(Load))]
public static class Mod
{
    private const string SupportedHash = "DDCEB87905B6096DEB7BE975922E24A53992453675DF26DF545B1C46B1826C5D";
    private static readonly FieldInfo StateField = AccessTools.Field(typeof(NRun), "_state");
    private static readonly FieldInfo ActiveTipsField = AccessTools.Field(typeof(NHoverTipSet), "_activeHoverTips");
    private static readonly Dictionary<string, (Task<History> Task, DateTime Started)> Cache = new();
    private static readonly ConditionalWeakTable<NCardRewardAlternativeButton, NHoverTipSet> SkipTips = new();

    public static void Load()
    {
        Harmony? harmony = null;
        try
        {
            using var stream = File.OpenRead(typeof(RunManager).Assembly.Location);
            if (Convert.ToHexString(SHA256.HashData(stream)) != SupportedHash)
            {
                Log.Warn("Run Lens disabled: unsupported game assembly. See README.");
                return;
            }
            var target = AccessTools.Method(typeof(NHoverTipSet), nameof(NHoverTipSet.CreateAndShow),
                new[] { typeof(Control), typeof(IEnumerable<IHoverTip>), typeof(HoverTipAlignment) });
            if (target == null) throw new MissingMethodException("NHoverTipSet.CreateAndShow");
            var selectFocus = AccessTools.DeclaredMethod(typeof(NCharacterSelectButton), "OnFocus")
                ?? throw new MissingMethodException("NCharacterSelectButton.OnFocus");
            harmony = new Harmony("local.runlens");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(Mod), nameof(AddStats)));
            harmony.Patch(selectFocus, postfix: new HarmonyMethod(typeof(Mod), nameof(CharacterFocus)));
            Capture.Install(harmony);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NCardRewardAlternativeButton), "OnFocus")
                ?? throw new MissingMethodException("NCardRewardAlternativeButton.OnFocus"),
                postfix: new HarmonyMethod(typeof(Mod), nameof(SkipFocus)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(NCardRewardAlternativeButton), "OnUnfocus")
                ?? throw new MissingMethodException("NCardRewardAlternativeButton.OnUnfocus"),
                postfix: new HarmonyMethod(typeof(Mod), nameof(SkipUnfocus)));
            Log.Info("Run Lens loaded.");
        }
        catch (Exception ex)
        {
            harmony?.UnpatchAll("local.runlens");
            Log.Warn("Run Lens could not initialize: " + ex.GetType().Name);
        }
    }

    internal static void InvalidateCache() => Cache.Clear();

    private static void AddStats(Control owner, ref IEnumerable<IHoverTip> hoverTips)
    {
        try
        {
            if (NRun.Instance is not { } run || StateField.GetValue(run) is not RunState state || state.IsGameOver)
                return;
            Player? player = LocalContext.GetMe((IPlayerCollection)state);
            if (player == null || !SaveManager.Instance.IsProfileInitialized) return;

            CardModel? card = (owner as NCardHolder)?.CardModel;
            RelicModel? relic = owner switch
            {
                NRelicInventoryHolder h => h.Relic?.Model,
                NRelicBasicHolder h => h.Relic?.Model,
                NTreasureRoomRelicHolder h => h.Relic?.Model,
                _ => null
            };
            bool potion = owner is NPotionHolder;
            if (card == null && relic == null && !potion) return;

            string text;
            LocString title;
            if (potion)
            {
                title = new LocString("static_hover_tips", "POTION_SLOT.title");
                text = PotionText(player);
            }
            else
            {
                var (data, pending) = GetHistory(player.Character.Id.ToString());
                if (card != null)
                {
                    title = card.TitleLocString;
                    text = data == null ? pending : CardText(data, card.Id.ToString());
                }
                else
                {
                    title = relic!.Title;
                    text = data == null ? pending : RelicText(data, relic.Id.ToString());
                }
            }
            hoverTips = hoverTips.Append(new HoverTip(title, text));
        }
        catch (Exception ex)
        {
            Log.Warn("Run Lens hover unavailable: " + ex.GetType().Name);
        }
    }

    private static (History? Data, string Pending) GetHistory(string? character)
    {
        ulong accountId = PlatformUtil.GetLocalPlayerId(PlatformUtil.PrimaryPlatform);
        string path = ProjectSettings.GlobalizePath(UserDataPathProvider.GetProfileScopedPath(
            SaveManager.Instance.CurrentProfileId, "saves/history"));
        string key = path + "\0" + (character ?? "<all>") + "\0" + accountId;
        if (!Cache.TryGetValue(key, out var item) || DateTime.UtcNow - item.Started > TimeSpan.FromMinutes(1))
        {
            item = (Task.Run(() =>
            {
                var data = History.Load(path, character, accountId);
                if (character != null)
                    data.Choices = ChoiceModel.Fit(ChoiceData.Load(ChoiceData.DirectoryFor(path, accountId), path, character, accountId));
                return data;
            }), DateTime.UtcNow);
            Cache[key] = item;
            if (Cache.Count > 20)
            {
                foreach (string oldKey in Cache.Where(kv => kv.Key != key)
                             .OrderBy(kv => kv.Value.Started).Take(Cache.Count - 20).Select(kv => kv.Key).ToArray())
                    Cache.Remove(oldKey);
            }
        }
        return item.Task.Status == TaskStatus.RanToCompletion
            ? (item.Task.Result, "")
            : (null, item.Task.IsFaulted ? "Local history unavailable." : "Local history loading...");
    }

    private static void CharacterFocus(NCharacterSelectButton __instance)
    {
        try
        {
            if (__instance.IsLocked || !SaveManager.Instance.IsProfileInitialized) return;
            if (ActiveTipsField.GetValue(null) is not Dictionary<Control, NHoverTipSet> active || active.ContainsKey(__instance))
                return;
            bool aggregate = __instance.Character is RandomCharacter or RotatingCharacter;
            var (data, pending) = GetHistory(aggregate ? null : __instance.Character.Id.ToString());
            string text = data == null ? pending : CharacterText(data, aggregate);
            NHoverTipSet.CreateAndShow(__instance, new HoverTip(__instance.Character.Title, text))
                ?.SetGlobalPosition(__instance.GlobalPosition + new Vector2(-90, -180));
        }
        catch (Exception ex) { Log.Warn("Run Lens character hover unavailable: " + ex.GetType().Name); }
    }

    private static string CharacterText(History data, bool aggregate)
    {
        if (!data.DirectoryExists) return "No local history directory for the active profile.";
        var estimate = WinFilter.Estimate(data.Outcomes);
        string label = aggregate ? "Overall A10, all characters (not Random-specific)" : "Character A10";
        string result = estimate is { } e
            ? $"{e.Probability * 100:0.0}% recent-weighted; {e.Wins}/{e.Runs} wins"
            : "No dated completed A10 runs.";
        return $"[b]{label}[/b]\n{result}\nKalman estimate ordered by run start; abandoned excluded.\n" +
            $"Undated excluded: {data.MissingTimestamp}; unreadable: {data.Invalid}.";
    }

    private static void SkipFocus(NCardRewardAlternativeButton __instance)
    {
        try
        {
            if (Capture.GetSkipButtonPlayer(__instance) is not { } player ||
                ActiveTipsField.GetValue(null) is not Dictionary<Control, NHoverTipSet> active ||
                active.ContainsKey(__instance)) return;
            var (data, pending) = GetHistory(player.Character.Id.ToString());
            string text = data == null ? pending : SkipText(data);
            var tip = NHoverTipSet.CreateAndShow(__instance,
                new HoverTip(new LocString("card_reward_ui", "OPTION_SKIP.name"), text));
            if (tip != null) { SkipTips.Remove(__instance); SkipTips.Add(__instance, tip); }
        }
        catch (Exception ex) { Log.Warn("Run Lens skip hover unavailable: " + ex.GetType().Name); }
    }

    private static void SkipUnfocus(NCardRewardAlternativeButton __instance)
    {
        try
        {
            if (SkipTips.TryGetValue(__instance, out var tip) &&
                ActiveTipsField.GetValue(null) is Dictionary<Control, NHoverTipSet> active &&
                active.TryGetValue(__instance, out var current) && ReferenceEquals(tip, current))
                NHoverTipSet.Remove(__instance);
            SkipTips.Remove(__instance);
        }
        catch (Exception ex) { Log.Warn("Run Lens skip hover unavailable: " + ex.GetType().Name); }
    }

    private static string SkipText(History data)
    {
        if (!data.DirectoryExists) return "No local history directory for the active profile.";
        if (!data.Choices.Counts.TryGetValue(ChoiceData.Skip, out var acts))
            return "[b]A10 captured Skip[/b]\nNo eligible completed offers yet.";
        var lines = new List<string> { "[b]A10 captured Skip[/b]", $"Choice rating: {data.Choices.Scores[ChoiceData.Skip]:0} (all acts)" };
        foreach (var (act, c) in acts.OrderBy(kv => kv.Key))
            lines.Add($"Act {act}: skip {Rate(c.Picked, c.Offered)}; win skipped {Rate(c.PickWins, c.Picked)}; card picked {Rate(c.PassWins, c.Passed)}");
        lines.Add("Skip only counts when the reward was ultimately skipped. Observational, not causal.");
        return string.Join("\n", lines);
    }

    private static string Rate(int wins, int count) =>
        count == 0 ? "— (0)" : $"{100.0 * wins / count:0.0}% ({wins}/{count})";

    private static string CardText(History data, string id)
    {
        if (!data.DirectoryExists) return "No local history directory for the active profile.";
        var lines = new List<string> { "[b]A10 captured offers (completed runs)[/b]" };
        if (data.Choices.Counts.TryGetValue(id, out var captured))
        {
            string skipRating = data.Choices.Scores.TryGetValue(ChoiceData.Skip, out var score) ? score.ToString("0") : "n/a";
            lines.Add($"Choice rating: {data.Choices.Scores[id]:0}; Skip: {skipRating} (all acts)");
            foreach (var (act, c) in captured.OrderBy(kv => kv.Key))
                lines.Add($"Act {act}: pick {Rate(c.Picked, c.Offered)}; win picked {Rate(c.PickWins, c.Picked)}; passed {Rate(c.PassWins, c.Passed)}");
            lines.Add($"Captured offers: {data.Choices.Events}; preference, not predicted win chance.");
        }
        else lines.Add("No eligible captured offers for this card yet.");
        if (Capture.OtherModsLoaded()) lines.Add("New capture disabled while other mods are loaded.");
        lines.Add("[b]A10 history: recorded picks[/b]");
        if (data.Cards.TryGetValue(id, out var acts))
        {
            foreach (var (act, c) in acts.OrderBy(kv => kv.Key))
                lines.Add($"Act {act}: {Rate(c.Wins, c.Picks)}");
            lines.Add($"Total: {Rate(acts.Values.Sum(c => c.Wins), acts.Values.Sum(c => c.Picks))}");
        }
        else lines.Add("No recorded picks.");
        lines.Add("Wins / picked entries; observational, not causal.");
        lines.Add($"Eligible local runs: {data.Loaded}; unreadable: {data.Invalid}");
        return string.Join("\n", lines);
    }

    private static string RelicText(History data, string id)
    {
        if (!data.DirectoryExists) return "No local history directory for the active profile.";
        data.Relics.TryGetValue(id, out var c);
        return "[b]Local A10 relic outcome[/b]\n" +
            $"Win with relic at run end: {Rate(c?.Wins ?? 0, c?.Picks ?? 0)}\n" +
            "Wins / finished runs retaining this relic. Observational; removed relics are not counted.\n" +
            $"Eligible local runs: {data.Loaded}; unreadable: {data.Invalid}";
    }

    private static string PotionText(Player player)
    {
        if (player.UnlockState.NumberOfRuns == 0 && player.UnlockState.EpochUnlockCount() == 0 && player.Character is Ironclad)
            return "[b]Potion reward[/b]\nTutorial rewards can override the normal roll; chance unavailable.";
        if (player.RunState.GameMode == GameMode.Blitz)
            return "[b]Potion reward[/b]\nBlitz replaces standard rewards; chance depends on encounter and room type.";
        float current = player.PlayerOdds.PotionReward.CurrentValue;
        bool forced = player.IsActiveForHooks && player.Relics.Any(r => r is WhiteBeastStatue && !r.IsMelted);
        string Chance(bool elite) => $"{100 * PotionMath.StandardChance(current, elite, forced):0.0}%";
        return "[b]Next standard combat potion roll[/b]\n" +
            $"Normal: {Chance(false)}; elite: {Chance(true)}; nonfinal boss: {Chance(false)}.\n" +
            "Final boss: no default rewards. Special encounters, extra rewards or other mods may override these odds.";
    }
}
