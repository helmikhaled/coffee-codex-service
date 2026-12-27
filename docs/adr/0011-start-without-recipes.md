# 11. Start Without Recipes

Accepted on 27 December 2026. Replaces the copying of recipes in [SPEC.md](../SPEC.md#moving-what-exists).

## Context

The library had 8 recipes, all by its owner. They were written before a recipe was tied to the list of drinks, and before anyone
could rate one. The first plan was to copy them.

## Decision

The new site opens with no recipes. The old ones are [kept as a document](../first-recipes.md), which nothing loads. The owner
writes new ones like everyone else, in the form for recipes and with a review. The command that copied recipes is gone. Cafes and the list of drinks stay.

## Considered

- **Copying them, then improving each.** Shared links go on working, but the owner prefers to create them again from a clean
  start.
- **Example recipes in the code.** Easy to forget there, and nobody can rate an example.

## Consequences

- A link to an old recipe opens the page of the drink it made.
- Drink pages ask for the first recipe until there is one.
- Trying the project locally also starts without recipes. The tests bring their own.
