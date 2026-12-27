# Architecture Model

## Purpose

The specs say what each feature does. Nothing says how the whole system fits together today: `docs/architecture.md` still
describes the first version, with recipes in a relational database. Someone who opens the repository should understand the
design in a few minutes, and be able to follow any part of it back to the spec that asked for it.

## Scope

Included

- `docs/architecture.md` describes the system as it is built, and says what is not live yet
- an ArchiMate 3.1 model of the motivation, business, application and technology layers, and of the move away from Postgres
- a picture of every view, drawn from the model
- a decision record for each choice that shaped the design
- an index of all specs, with their status, code and tests
- the same for coffee-codex-client, which points here for everything that both share
- removing what is left of the project templates

Not included

- changes to features, the API or the data
- changes to existing specs, `docs/SPEC.md` or `docs/vision.md`. They record what was decided at the time. Where a later
  decision replaced one, the index says so

## Rules

- **The model is the source.** Pictures are drawn from it and never edited by hand, so they cannot disagree.
- **It opens in other tools.** The model is one file in the Open Group's exchange format, which Archi and other ArchiMate tools
  import.
- **Only what exists.** An element is in the model when it is in the code or the settings. What is built but not live is marked.
- **Decisions are not rewritten.** A decision that changes gets a new record, and the old one says which one replaced it.
- **Nothing private.** No names of Azure resources, no costs, no keys and no links to private documents.

## Acceptance Criteria

- Every element and relationship in a view exists in the model, and every relationship is one that ArchiMate allows.
- Drawing the pictures again without changing the model changes no file.
- Every table, partition, role and endpoint group in `docs/architecture.md` is in the code, and the other way around.
- Every link and code path in the documents of both repositories leads somewhere.
- No existing spec has changed.
- Both repositories build, and all tests pass.
