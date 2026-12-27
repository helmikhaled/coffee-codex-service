# 3. Work Out Shared Numbers in the Background

Accepted on 26 December 2026.

## Context

A score of a drink at a cafe depends on the cups of many people, and so do usual prices and "brewed at home 12 times". Working
them out for every visitor is slow. Working them out while saving a cup would make two people who rate the same cafe wait for each
other.

## Decision

Split writing and reading. Saving a cup changes only the person's own rows and leaves a message in a queue. A worker inside the API
works out what this person adds, puts it together with everyone else's part, and saves the results on the cafes and recipes.

## Considered

- **A separate service for the worker.** It would be one more thing to host and deploy, for work that takes a moment.
- **One row per cafe and person** instead of one per person. A row per person is replaced as a whole, so it cannot drift.

## Consequences

- People see their own list at once, and shared scores about 5 to 10 seconds later.
- The message is sent before the save and shows up 5 seconds later, so a change is never forgotten.
- Handling a message twice gives the same result, and everything can be made again with `rebuild-read-models`.
- When the API sleeps, so does the worker. It catches up on waking.
