# Agent instructions

This project is a local-only Slay the Spire 2 statistics mod. Read the project
README and the relevant project documentation before making changes.

- Keep the documentation for each affected part of the project up to date in
  the same change as the implementation. Document metric definitions,
  assumptions, compatibility, validation, and known limitations accurately.
- Preserve profile and character separation. Never transmit local game history
  or other private data to external services.
- Separate historical statistics by exact ascension and game mode, and label the filters.
- Treat Skip as an explicit choice in card-choice ratings where it is actually
  available. Explain how missing or ambiguous history is handled.
- Describe win percentages as observational associations, not causal effects.
- Read game saves without modifying them. Do not install into the game
  directory without the user's approval.
- Validate changes with focused tests and a build when the necessary tools are
  available. Report anything that could not be verified.

Role-specific guidance is in `.github/agents/`.
