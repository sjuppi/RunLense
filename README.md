# Run Lens

Run Lens is an **experimental** local-only Slay the Spire 2 mod for the installed Windows build **v0.114.0**. It adds:

* concise recorded picked-card wins and win percentages, observational card WAR, and a multi-option choice rating on card hover tips;
* for eligible future card reward choices, Skip has its own rating and reward-screen hover;
* final-inventory relic wins and win percentages on supported relic hover tips, with WAR unavailable;
* recorded event-option and ancient relic-option selections and their win percentage on option hover;
* a recent-weighted character win estimate and raw wins/sample count on character-selection hover;
* current standard-combat potion roll chances to potion-slot hover tips.

Historical metrics are filtered to the **exact current or selected ascension, game mode, standard/custom rules, multiplayer status, and modifier set**. Ascension 0 is included. Each hover labels its filter; no other ascension, mode, character, profile, modifier set, or solo/multiplayer cohort is silently combined. The current game exposes Standard, Daily, Dread, and Blitz modes; unsupported or unrecognized history values are excluded as ambiguous. Random/Rotating buttons show that no Random-specific history is available rather than pooling other characters. Percentages show raw wins and sample counts. The character estimate is a smoothed estimate, not raw wins divided by runs. Potion chances are live game odds and are not filtered by historical cohort. Historical associations are not causal estimates.

Card `Picked/won` counts recorded picks and wins, including repeated picks within a run. Card WAR is the sum over acts with both picked and passed captured offers of `picked wins - (passed wins / passed count) * picked count`; it is `n/a` if no act has both. It is an observational approximation, not a causal effect. Rating is the existing choice-preference model, including Skip when offered. Relic `Picked/won` counts runs ending with the relic and their wins, not all acquisitions; its WAR is `n/a` because replacement choices are unavailable. A missing history directory displays `n/a`, rather than treating missing data as zero.

Event-option counts use the game's recorded selections in completed, non-abandoned matching runs; win% is wins divided by selections, including repeated selections in a run. History identifies options by event and saved localization key, so different choices sharing a saved key are combined, and missing or ambiguous event identities are excluded. Options the game does not record show `n/a`. In shared multiplayer events the recorded selection is the resolved group choice, not necessarily the local player's vote. Win% is an observational association, not the effect of choosing the option.

Ancient relic options use the game's separate ancient-choice history, counting only entries marked chosen, keyed by ancient and option title. Unchosen offers are not selections. Missing or ambiguous identities are excluded, and different options sharing a title key are combined. These counts do not measure final relic ownership, and the win percentage is observational, not causal. Missing history shows `n/a`; a present history with no recorded selections shows zero and an unavailable win percentage.

### Editing item displays

Edit the `Templates` dictionary at the top of `src\ItemText.cs`, then rebuild. Its `card` and `relic` strings use `\n` for line breaks and the placeholders `{filter}`, `{picked}`, `{won}`, `{win}`, `{war}`, and (cards only) `{rating}`. The formatter supplies `n/a` where a metric is unavailable. Keep `{filter}` and the required metric labels and placeholders in your templates to retain cohort labeling and the documented display; do not add a relic rating. This is a source edit, not a runtime configuration file.

## Choice-data limitations

Existing history does not preserve choice boundaries or Skip availability, so it is **never** used to infer offers, passed-over outcomes, WAR, or choice ratings. Those metrics start empty and accumulate only from supported future reward selections in completed, non-abandoned runs in the current cohort. Card Picked/won and Win% come from recorded picks, independently of captured offers. A reward-screen Skip is counted only if the reward is ultimately left unclaimed, not merely when the player returns to the rewards screen.

Capture is conservative: it excludes other loaded mods, extra non-Skip alternatives, duplicate card IDs, multi-picks, unresolved rewards, and choices from before a crash or reload. If a reroll is available, the pre-reroll offer is excluded; the resulting offer can be captured only when it has no extra alternative other than Skip, if Skip is available. An offer without Skip is included only when the screen has no alternatives. Capture takes effect in future runs after installation; no data is retroactively inferred. New sidecars record the complete cohort. Existing version-1 A10 sidecars are kept unchanged and can be used only when their exact matching run-history file and fingerprint safely identify the cohort; otherwise they are explicitly excluded as ambiguous. Outcome association requires the exact matching local completed history, so absent, modified, or replaced histories make captured events unavailable.

Potion numbers are the probability of the **standard reward roll**, by fight type, given current state. They are not an unconditional prediction for an unidentified future fight: final bosses have no default rewards, tutorial and Blitz rewards differ, and special encounters, extra rewards or other mods can replace rewards. Tutorial and Blitz explicitly show unavailable instead. See [docs\architecture.md](docs\architecture.md).

## Build and installation

The build requires .NET 9 SDK and the installed game's managed assemblies. From this workspace:

```powershell
& '.\.tools\dotnet\dotnet.exe' build RunLens.csproj -c Release
```

Alternatively use `dotnet build RunLens.csproj -c Release` with a .NET 9 SDK on PATH. If Steam is elsewhere, add `-p:GameDir="X:\path\to\Slay the Spire 2\data_sts2_windows_x86_64"`. The build puts `RunLens.dll` and `RunLens.json` in `dist\RunLens`. It does not install or touch game files. To install **manually**, close the game and copy that folder into `Slay the Spire 2\mods\RunLens`; enable the mod in game. Remove that folder to uninstall.

The game treats any loaded mod as modded, even a cosmetic one: on first modded startup it may copy vanilla profile saves and histories to its separate `modded` directory. Run Lens itself does not perform that copy or alter saves. It reads only whichever profile directory the game currently selects; it does not merge vanilla and modded histories.

Only the exact installed `sts2.dll` SHA-256 `DDCEB87905B6096DEB7BE975922E24A53992453675DF26DF545B1C46B1826C5D` is supported; the mod disables its patch if the assembly differs. Game updates require investigation, recompilation, and a new compatibility fingerprint. Compatibility does not establish visual or multiplayer compatibility with other mods.

## Tests

```powershell
& '.\.tools\dotnet\dotnet.exe' run --project tests\Tests.csproj
& '.\.tools\dotnet\dotnet.exe' run --project tests\smoke\Smoke.csproj -- 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64'
```

The first tests parsing, event and ancient selections, A0 and available-ascension bounds, mode/custom/modifier/multiplayer separation, profile/player/character isolation, abandoned runs, version-1 capture compatibility, capture lifecycle, duplicate/rollback rejection, item formatting and WAR, the multi-option model, the timestamp-ordered Kalman filter, invalid files, and potion math using synthetic data. To additionally check a local history directory without modifying it, append five arguments to the first command: `-- '<active history directory>' 'CHARACTER.IRONCLAD' <account-id> <ascension> <mode>`. That optional check reports only aggregate counts. The smoke test binds the Harmony patches and checks event and ancient-history serialization against the installed managed assembly, but does **not** initialize Godot or exercise an in-game reward or hover. In-game verification is still required.

No run history, identifiers, or statistics are transmitted by this mod. It never writes game saves or histories. Completed captured choices are stored separately under `%LOCALAPPDATA%\RunLens\profiles\<profile-hash>`; deleting that directory removes the captured data. See the architecture document for privacy, reliability, and the estimator.
