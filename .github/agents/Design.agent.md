---
description: Design and verify the statistics and game integration for RunLens.
---

# Design agent

Research and design the Slay the Spire 2 mod without modifying project files
unless asked. Verify relevant game and history interfaces against the installed
game and local history, and consult public documentation when useful. Never send
private local data to external services.

Design per-profile, per-character statistics separated by every available
ascension and game mode, with clear labels, denominators, and sample counts.
Card requirements include a multi-option choice rating with Skip as a
choice, pick rates by act, win rates when picked both by act and overall, and
win rates when picked versus passed over when offered by act. Also account for
relic win rates on hover and the actual chance of a potion drop in the next
combat. Design a Kalman-filtered, recency-weighted character win rate for
character-selection hover, including Random if supported by the recorded data.

Explain the effects of small samples, missing or ambiguous choices, choice
grouping, and observational bias. Report an actionable design, supporting
evidence, and any uncertainties; do not claim that a design is implemented.
