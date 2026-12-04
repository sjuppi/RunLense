# Run Lens

Run Lens is an **experimental** local-only Slay the Spire 2 mod for the installed Windows build **v0.114.0**. It adds:

* recorded A10 picked-card win percentages by act and in total to card hover tips;
* for eligible future card reward choices, a multi-option choice rating, per-act pick rate, and picked-versus-passed win percentages, with counts; Skip has its own rating and reward-screen hover;
* the A10 win percentage for runs ending with a relic to supported relic hover tips;
* a recent-weighted A10 win estimate and raw wins/sample count on character-selection hover;
* current standard-combat potion roll chances to potion-slot hover tips.

**All history metrics include only runs recorded at exactly Ascension 10**, regardless of the current run's ascension. They are scoped to the active profile and local character; Random/Rotating character buttons show an explicitly labeled overall A10 estimate across characters, not a Random-specific win rate. Historical percentages show raw wins and sample counts. The character estimate is a smoothed estimate, not the raw wins divided by runs. Potion chances are live game odds and are not filtered by ascension. Historical associations are not causal estimates.

## Choice-data limitations

Existing history does not preserve choice boundaries or Skip availability, so it is **never** used to infer offers, pick rates, passed-over outcomes, or choice ratings. Those metrics start empty and accumulate only from supported future reward selections in completed, non-abandoned A10 runs. On card hover, “captured offers” is separate from the older “history: recorded picks.” A reward-screen Skip is counted only if the reward is ultimately left unclaimed, not merely when the player returns to the rewards screen.

Capture is conservative: it excludes other loaded mods, extra non-Skip alternatives, duplicate card IDs, multi-picks, unresolved rewards, and choices from before a crash or reload. If a reroll is available, the pre-reroll offer is excluded; the resulting offer can be captured only when it has no extra alternative other than Skip, if Skip is available. An offer without Skip is included only when the screen has no alternatives. Capture takes effect in future runs after installation; no data is retroactively inferred. Outcome association requires the exact matching local completed history, so absent, modified, or replaced histories make captured events unavailable.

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

The first tests parsing, A9/A11 exclusion, profile/player/character isolation, abandoned runs, capture lifecycle, duplicate/rollback rejection, the multi-option model, the timestamp-ordered Kalman filter, invalid files, and potion math using synthetic data. To additionally test real local data without modifying it, append to the first command: `-- '<active history directory>' 'CHARACTER.IRONCLAD' <account-id>`. The smoke test binds the Harmony patches against the actual installed managed assembly, but does **not** initialize Godot or exercise an in-game reward or hover. In-game verification is still required.

No run history, identifiers, or statistics are transmitted by this mod. It never writes game saves or histories. Completed captured choices are stored separately under `%LOCALAPPDATA%\RunLens\profiles\<profile-hash>`; deleting that directory removes the captured data. See the architecture document for privacy, reliability, and the estimator.
