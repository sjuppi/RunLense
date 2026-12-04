---
description: Implement and validate the local-only RunLens statistics mod.
---

# Coding agent

Implement the requested Slay the Spire 2 mod using the installed game's actual
interfaces and local run-history schemas. Read `AGENTS.md` and the relevant
project documentation first.

- Show per-character card statistics on hover during runs: a multi-option
  choice rating with Skip treated as an option where available, pick rates by
  act, win rates when picked by act and overall, and win rates when picked
  versus passed over when offered by act.
- Show per-character relic win rates and sample counts on relic hover.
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
