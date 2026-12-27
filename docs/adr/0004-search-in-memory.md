# 4. Search in the Memory of the API

Accepted on 26 December 2026.

## Context

"seng huat" has to find "Kedai Kopi Seng Huat", also with a typo. Postgres did that with `pg_trgm`. Azure Tables can only find rows
by their keys.

## Decision

Each copy of the API keeps all cafes, recipes and menus in memory and searches there, with the same rules for typos. It fetches
only rows that changed, at most every 30 seconds.

## Considered

- **A search service.** It is a paid service, and 2,400 cafes do not need one.

## Consequences

- Answers need no call to storage, and drink pages and preview pictures use the same data.
- A change can take up to 30 seconds to show on another copy of the API.
- Rows of the catalogue are emptied instead of deleted, or copies would not notice.
- It suits up to roughly 50,000 cafes, which is an estimate.
