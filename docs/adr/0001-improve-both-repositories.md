# 1. Improve Both Repositories Instead of Starting Again

Accepted on 26 December 2026.

## Context

Coffee Codex was a recipe library: an Angular app, a .NET API and a sign-in with Auth0. "Rank Every Cup" adds cafes, cups, ranking
and shared recipes, which is several times what was there.

## Decision

Keep both repositories, their hosting and Auth0, and build the revamp in them step by step.

## Considered

- **One new Next.js app for everything.** A first version was started because of a misunderstanding and is not used. It would
  have replaced working code, its tests and two deployments before adding anything that people notice.

## Consequences

- Old recipe links and accounts keep working without a special step.
- The specs show one story from the first version to this one.
- The app has no server, so link previews need [another way](0009-preview-pages-as-files.md).
