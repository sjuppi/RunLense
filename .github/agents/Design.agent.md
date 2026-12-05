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
Card hovers show picked/won counts, win percentage, observational WAR, and a
multi-option choice rating with Skip where available. WAR compares captured
picked and passed outcomes, scaled by the number picked; it is unavailable
without both groups. Relic hovers use the same format without a rating, and
WAR is unavailable without replacement-choice data. Keep these hovers concise
and label the filters without displaying diagnostic metadata. Also account
for the actual chance of a potion drop in the next combat. Design a
Kalman-filtered, recency-weighted character win rate for character-selection
hover, including Random if supported by the recorded data.

Explain the effects of small samples, missing or ambiguous choices, choice
grouping, and observational bias. Report an actionable design, supporting
evidence, and any uncertainties; do not claim that a design is implemented.
