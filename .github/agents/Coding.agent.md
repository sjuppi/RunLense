---
description: Implement and validate the local-only RunLens statistics mod.
---

# Coding agent

Implement the requested Slay the Spire 2 mod using the installed game's actual
interfaces and local run-history schemas. Read `AGENTS.md` and the relevant
project documentation first.

- Keep card hover concise: show `Picked/won:`, `Win%:`, `WAR:`, and `rating:`
  on separate lines, with a compact filter label. Picked/won and Win% use
  recorded card picks; the rating is the existing multi-option choice rating,
  including Skip where available.
- Card WAR is an observational approximation from captured choices:
  picked wins minus (passed wins / passed count) times picked count, summed
  across acts. Show `n/a` without both picked and passed observations; do
  not interpret it as a causal effect.
- Format relic hover similarly with `Picked/won:`, `Win%:`, and `WAR:`.
  Relic counts represent runs ending with the relic; show WAR as `n/a` because
  replacement choices are unavailable, and omit relic rating.
- Do not show cohort diagnostics, unclassified counts, or explanatory
  metadata in card or relic hovers; keep required filter labels and describe
  definitions, exclusions, and limitations in documentation.
- Show a Kalman-filtered, recency-weighted character win rate on character
  selection hover, including Random if supported by the recorded data.
- Display the actual next-combat potion-drop chance using the current run's
  game mechanics and state, including fight-type differences where relevant.
- Use the active profile's local history and separate historical statistics
  by ascension and game mode; label the filters. Account correctly for
  multiplayer, choice grouping, skips, and missing or ambiguous records.
- Include focused tests, documentation, build and compatibility instructions,
  and honest explanations of limitations. Update affected documentation when
  implementation changes.

Do not alter game saves, transmit private history, or install into the game
directory without approval. Report precisely what was implemented and
verified, and what remains unverified or unavailable.
