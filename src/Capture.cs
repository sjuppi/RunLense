using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Rewards;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using Godot;

namespace RunLens;

public static class Capture
{
    private sealed class RunBuffer
    {
        public required string HistoryPath;
        public required ulong Account;
        public required ulong Player;
        public required string Character;
        public required RunCohort Cohort;
        public readonly Dictionary<(int, int, int), ChoiceEvent?> Events = new();
    }

    private static readonly FieldInfo OptionsField = AccessTools.Field(typeof(NCardRewardSelectionScreen), "_options");
    private static readonly FieldInfo AlternativesField = AccessTools.Field(typeof(NCardRewardSelectionScreen), "_extraOptions");
    private static readonly FieldInfo StartField = AccessTools.Field(typeof(RunManager), "_startTime");
    private static readonly Dictionary<IRunState, RunBuffer> Buffers = new();
    private static readonly ConditionalWeakTable<CardReward, ChoiceAttempt> Attempts = new();
    private static readonly ConditionalWeakTable<NCardRewardSelectionScreen, CardReward> Screens = new();
    [ThreadStatic] private static CardReward? opening;

    public static bool OtherModsLoaded() =>
        ModManager.GetLoadedMods().Any(m => m.manifest?.id != "RunLens");

    public static Player? GetSkipButtonPlayer(NCardRewardAlternativeButton button)
    {
        var parent = button.GetParent();
        if (parent == null) return null;
        var children = parent.GetChildren().OfType<NCardRewardAlternativeButton>()
            .Where(b => !b.IsQueuedForDeletion()).ToArray();
        int index = Array.IndexOf(children, button);
        Node? node = parent;
        while (node != null && node is not NCardRewardSelectionScreen) node = node.GetParent();
        if (node is not NCardRewardSelectionScreen screen || !Screens.TryGetValue(screen, out var reward)) return null;
        var alternatives = (IReadOnlyList<CardRewardAlternative>)AlternativesField.GetValue(screen)!;
        if (children.Length != alternatives.Count || index < 0 || index >= alternatives.Count ||
            alternatives[index].OptionId != "Skip" ||
            alternatives[index].AfterSelected != PostAlternateCardRewardAction.EndSelectionAndDoNotCompleteReward ||
            !reward.CanSkip || !LocalContext.IsMe(reward.Player)) return null;
        return reward.Player;
    }

    public static void Install(Harmony harmony)
    {
        void Patch(MethodInfo target, string? prefix = null, string? postfix = null) =>
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(Capture), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(Capture), postfix));
        MethodInfo Required(Type type, string name) =>
            AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);
        Patch(Required(typeof(CardReward), "OnSelect"), nameof(OpenPrefix), nameof(OpenPostfix));
        Patch(Required(typeof(NCardRewardSelectionScreen), "ShowScreen"), postfix: nameof(ScreenPostfix));
        Patch(Required(typeof(NCardRewardSelectionScreen), "SelectCard"), prefix: nameof(SelectPrefix));
        Patch(Required(typeof(NCardRewardSelectionScreen), "OnAlternateRewardSelected"), prefix: nameof(AlternativePrefix));
        Patch(Required(typeof(CardReward), "OnSkipped"), postfix: nameof(SkippedPostfix));
        Patch(Required(typeof(SaveManager), "SaveRunHistory"), postfix: nameof(HistoryPostfix));
        Patch(Required(typeof(RunManager), "CleanUp"), postfix: nameof(CleanupPostfix));
    }

    private static void OpenPrefix(CardReward __instance, out CardReward? __state)
    {
        __state = opening;
        opening = __instance;
        try
        {
            Attempts.Remove(__instance);
            Attempts.Add(__instance, new ChoiceAttempt());
        }
        catch (Exception ex) { opening = null; Log.Warn("Run Lens capture setup unavailable: " + ex.GetType().Name); }
    }

    private static void OpenPostfix(CardReward __instance, Task<bool> __result, CardReward? __state)
    {
        opening = __state;
        if (Attempts.TryGetValue(__instance, out var attempt)) ObserveSelection(__instance, attempt, __result);
    }

    private static void ScreenPostfix(NCardRewardSelectionScreen? __result)
    {
        try
        {
            if (__result != null && opening != null)
            {
                Screens.Remove(__result);
                Screens.Add(__result, opening);
            }
        }
        catch (Exception ex) { Log.Warn("Run Lens capture setup unavailable: " + ex.GetType().Name); }
    }

    private static void SelectPrefix(NCardRewardSelectionScreen __instance, NCardHolder cardHolder)
    {
        try
        {
            if (!Screens.TryGetValue(__instance, out var reward) || !Attempts.TryGetValue(reward, out var attempt)) return;
            attempt.Select(Snapshot(__instance, reward, cardHolder.CardModel?.Id.ToString()));
        }
        catch (Exception ex) { Log.Warn("Run Lens choice capture unavailable: " + ex.GetType().Name); }
    }

    private static void AlternativePrefix(NCardRewardSelectionScreen __instance, int index)
    {
        try
        {
            if (!Screens.TryGetValue(__instance, out var reward) || !Attempts.TryGetValue(reward, out var attempt)) return;
            var alternatives = (IReadOnlyList<CardRewardAlternative>)AlternativesField.GetValue(__instance)!;
            if (index < 0 || index >= alternatives.Count) return;
            if (alternatives[index].OptionId == "REROLL") { attempt.Reroll(); return; }
            attempt.Select(index == 0 ? Snapshot(__instance, reward, ChoiceData.Skip) : null);
        }
        catch (Exception ex) { Log.Warn("Run Lens choice capture unavailable: " + ex.GetType().Name); }
    }

    private static ChoiceEvent? Snapshot(NCardRewardSelectionScreen screen, CardReward reward, string? choice)
    {
        var player = reward.Player;
        var state = player.RunState;
        if (OtherModsLoaded() || !LocalContext.IsMe(player) || state.IsGameOver ||
            CohortFor(state) == null ||
            !SaveManager.Instance.IsProfileInitialized || choice == null) return null;
        var alternatives = (IReadOnlyList<CardRewardAlternative>)AlternativesField.GetValue(screen)!;
        bool skip = reward.CanSkip && alternatives.Count == 1 && alternatives[0].OptionId == "Skip" &&
            alternatives[0].AfterSelected == PostAlternateCardRewardAction.EndSelectionAndDoNotCompleteReward;
        if (!skip && (reward.CanSkip || alternatives.Count != 0)) return null;
        if (choice == ChoiceData.Skip && !skip) return null;
        var options = (IReadOnlyList<CardCreationResult>)OptionsField.GetValue(screen)!;
        var cards = options.Select(c => c.Card.Id.ToString()).ToArray();
        if (cards.Length < 2 || cards.Distinct(StringComparer.Ordinal).Count() != cards.Length ||
            (choice != ChoiceData.Skip && !cards.Contains(choice, StringComparer.Ordinal))) return null;
        int act = state.CurrentActIndex;
        if (act < 0 || act >= state.MapPointHistory.Count || state.MapPointHistory[act].Count == 0 ||
            state.CurrentMapPointHistoryEntry == null) return null;
        int offset = state.CurrentMapPointHistoryEntry.GetEntry(player.NetId).CardChoices.Count;
        return new ChoiceEvent(act + 1, state.MapPointHistory[act].Count - 1, offset, cards, skip, choice);
    }

    private static async void ObserveSelection(CardReward reward, ChoiceAttempt attempt, Task<bool> task)
    {
        try
        {
            bool completed = await task;
            if (attempt.CompletedPick(completed) is { } candidate)
                Record(reward, candidate);
        }
        catch (Exception ex) { Log.Warn("Run Lens choice observation ended: " + ex.GetType().Name); }
    }

    private static void SkippedPostfix(CardReward __instance)
    {
        try
        {
            if (Attempts.TryGetValue(__instance, out var attempt) && attempt.FinalSkip() is { } candidate)
                Record(__instance, candidate);
            Attempts.Remove(__instance);
        }
        catch (Exception ex) { Log.Warn("Run Lens skip capture unavailable: " + ex.GetType().Name); }
    }

    private static void Record(CardReward reward, ChoiceEvent choice)
    {
        var player = reward.Player;
        var state = player.RunState;
        RunCohort? cohort = CohortFor(state);
        if (!LocalContext.IsMe(player) || cohort == null ||
            state.CurrentActIndex + 1 != choice.Act || state.MapPointHistory[choice.Act - 1].Count - 1 != choice.Floor)
            return;
        var entries = state.CurrentMapPointHistoryEntry!.GetEntry(player.NetId).CardChoices
            .Select(c => (c.Card.Id?.ToString() ?? "", c.wasPicked)).ToArray();
        if (!ChoiceData.Matches(choice, entries)) return;
        ulong account = PlatformUtil.GetLocalPlayerId(PlatformUtil.PrimaryPlatform);
        string path = ProjectSettings.GlobalizePath(UserDataPathProvider.GetProfileScopedPath(
            SaveManager.Instance.CurrentProfileId, "saves/history"));
        string character = player.Character.Id.ToString();
        if (!Buffers.TryGetValue(state, out var buffer))
        {
            buffer = new RunBuffer
            {
                HistoryPath = path,
                Account = account,
                Player = player.NetId,
                Character = character,
                Cohort = cohort
            };
            Buffers.Add(state, buffer);
        }
        if (buffer.HistoryPath != path || buffer.Account != account || buffer.Player != player.NetId ||
            buffer.Character != character || buffer.Cohort != cohort)
            return;
        var key = (choice.Act, choice.Floor, choice.Offset);
        if (buffer.Events.ContainsKey(key)) buffer.Events[key] = null;
        else buffer.Events.Add(key, choice);
    }

    private static void HistoryPostfix(RunHistory history)
    {
        try
        {
            if (OtherModsLoaded() || history.WasAbandoned || history.StartTime <= 0 ||
                StartField.GetValue(RunManager.Instance) is not long start || history.StartTime != start) return;
            var state = Buffers.Keys.SingleOrDefault(s => s.Players.Any(LocalContext.IsMe));
            if (state == null || !Buffers.Remove(state, out var buffer)) return;
            ulong account = PlatformUtil.GetLocalPlayerId(PlatformUtil.PrimaryPlatform);
            string path = ProjectSettings.GlobalizePath(UserDataPathProvider.GetProfileScopedPath(
                SaveManager.Instance.CurrentProfileId, "saves/history"));
            if (buffer.HistoryPath != path || buffer.Account != account ||
                history.Players.Count(p => p.Id == buffer.Player && p.Character.ToString() == buffer.Character) != 1) return;
            string json = JsonSerializationUtility.ToJson(history);
            using var document = System.Text.Json.JsonDocument.Parse(json);
            if (!RunCohort.TryFromHistory(document.RootElement, out var savedCohort) ||
                savedCohort != buffer.Cohort) return;
            var record = new CapturedRun(2, start, account, buffer.Player, buffer.Character,
                ChoiceData.Digest(json), buffer.Events.Values.OfType<ChoiceEvent>().ToArray(), buffer.Cohort);
            if (ChoiceData.Validate(record, json, buffer.Character, account, buffer.Cohort).Count == 0) return;
            ChoiceData.Write(ChoiceData.DirectoryFor(path, account), record);
            Mod.InvalidateCache();
        }
        catch (Exception ex) { Log.Warn("Run Lens could not save captured choices: " + ex.GetType().Name); }
    }

    private static void CleanupPostfix() => Buffers.Clear();

    private static RunCohort? CohortFor(IRunState state) =>
        RunCohort.Create(state.AscensionLevel, state.GameMode.ToString(), state.IsCustomGame,
            state.Players.Count > 1, state.Modifiers.Select(modifier => modifier.Id.ToString()));
}
