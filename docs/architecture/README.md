# Architecture Model

[coffee-codex.archimate.xml](coffee-codex.archimate.xml) is the ArchiMate 3.1 model of Coffee Codex, in the Open Group's exchange
format. The pictures are drawn from it, so change the model and never a picture. [architecture.md](../architecture.md) explains
them.

| View | Question it answers |
| --- | --- |
| [1. Motivation](1-motivation.svg) | Why does it exist, and which principles follow from that? |
| [2. Business](2-business.svg) | Who does what, and which services do they get? |
| [3. Layers](3-layers.svg) | How do business, application and technology connect? |
| [4. Application](4-application.svg) | Which parts are there, and what do they exchange? |
| [5. Logging a cup](5-logging-a-cup.svg) | How does one cup become a rating that everyone sees? |
| [6. Signing in](6-signing-in.svg) | How is a person recognised, and what do we keep? |
| [7. Link previews](7-link-previews.svg) | How does a shared link show an answer? |
| [8. Technology](8-technology.svg) | Where does it run, and how does it get there? |
| [9. Data](9-data.svg) | Which table keeps which data? |
| [10. Migration](10-migration.svg) | What changes with the move from Postgres? |

## Change it

1. In [Archi](https://www.archimatetool.com), import the file as an Open Exchange model, and change it.
2. Export it as an Open Exchange file over the old one.
3. Check it and draw the pictures again. This needs only Node.js:

   ```powershell
   node tools/architecture/draw.mjs
   ```

The script refuses a relationship that ArchiMate does not allow, an element that no view shows, boxes that overlap, and a box inside
another that is not part of it. The test workflow runs it with `--check`, which also fails when a picture is out of date.

## Read it

Yellow is business, blue is application, green is technology, purple is motivation. Boxes with round corners do something, square
ones are something.

| Line | Means |
| --- | --- |
| Solid, open arrow | Serves |
| Dotted, open triangle | Realizes |
| Dotted, open arrow | Reads, or writes when the arrow is at the data |
| Solid, filled arrow | Triggers the next step |
| Solid, dot and filled arrow | Is assigned to, or performs |
| Dashed, filled arrow | Sends something to |
| Dashed, open arrow | Influences |
| Solid, open triangle | Is a kind of |
| A box in a box | Is a part of it, or runs on it |
