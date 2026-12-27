# Architecture Model Plan

- `docs/architecture/coffee-codex.archimate.xml` is the model, with the layout of each view in it. To change it, import it in
  Archi, edit, and export it again as an Open Exchange file.
- `tools/architecture/draw.mjs` reads the model, checks it and writes one SVG per view next to it. It needs only Node.js. SVG,
  because it stays sharp, shows on GitHub and gives readable differences.
- `draw.mjs --check` draws nothing. It fails when the model has a mistake or a picture is out of date, so the test workflow
  runs it.
- `docs/architecture.md` follows the layers of the model, with a picture for each part.
- `docs/adr/` has one short file for each decision: context, decision, what else was considered, consequences.
- `docs/README.md` explains the way of working and lists every spec.

## Views

| View | Question it answers |
| --- | --- |
| Motivation | Why does it exist, and which principles follow from that? |
| Business | Who does what, and which services do they get? |
| Layers | How do business, application and technology connect? |
| Application | Which parts are there, and what do they exchange? |
| Logging a cup | How does one cup become a rating that everyone sees? |
| Signing in | How is a person recognised, and what do we keep? |
| Link previews | How does a shared link show an answer? |
| Technology | Where does it run, and how does it get there? |
| Data | Which table keeps which data? |
| Migration | What changes with the move from Postgres? |

## Risks

- A model that nobody updates is worse than none. The check in the workflow catches pictures that are out of date, but not a
  model that no longer matches the code. A spec that changes the architecture therefore has a task to update the model.
