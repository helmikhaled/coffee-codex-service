# 6. All Photos Private, Served by the API

Accepted on 26 December 2026. Replaces the public image addresses that the first version used.

## Context

Members upload photos for recipes and cups. A photo of a new recipe must not show before a moderator has seen it, and the photo of
a cup is only for its owner.

## Decision

One private container. The API hands out each photo after checking who asks and what the photo is on.

## Considered

- **A public container for approved photos** next to a private one. Every approval would move a file, and a mistake would show a
  photo to everyone.

## Consequences

- Nothing is public by accident, and taking a recipe down hides its photos at once.
- Every photo passes through the API the first time. Browsers keep it after that.
- Photos that nothing used for a week are deleted at night.
