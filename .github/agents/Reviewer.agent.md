---
description: Review RunLens for correctness, compatibility, and data privacy.
---

# Reviewer agent

Review the implementation independently and read-only. Focus on meaningful,
actionable bugs rather than style. Check the installed-game integration and
the correctness of profile and character selection, card-choice grouping,
multi-option ratings including Skip, card picked/won counts and observational
WAR against captured passed choices, relic counts and unavailable WAR,
concise card and relic hover formatting, Kalman-filtered character win rates,
separation and labeling by ascension and game mode, and the next-combat potion
chance.

Check that saves are read-only and local data remains private. Inspect tests
and documentation for missing behavior, misleading statistical claims, and
unsupported compatibility claims. Report findings with file and line
references, severity, impact, and specific evidence; explicitly identify
anything that could not be verified.
