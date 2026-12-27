# 9. Preview Pages as Files

Accepted on 26 December 2026.

## Context

Chat apps read the HTML of a link and do not run the app, so every link looked the same. A shared link should show the answer: the
best cafes for this drink in this area.

## Decision

After each build, a script writes a copy of `index.html` for every drink, area, language and recipe, with its own title and picture
address. The API draws the picture when it is asked for, and keeps it for an hour.

## Considered

- **A function that answers every shared address.** It sleeps when unused, so the first visitor waits.
- **Links on the address of the API.** People would not recognise them.
- **Rendering the whole app on a server.** It needs a paid plan or another host.

## Consequences

- Opening a shared link is as fast as opening the app.
- About 5,900 files, where the free plan allows 15,000. More areas or languages have to fit in that.
- A new recipe has a general preview until the next build, which runs every night.
- The number of pictures is fixed, because only known drinks and areas are drawn.
