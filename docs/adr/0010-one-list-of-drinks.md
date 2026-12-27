# 10. One List of Drinks, With Add-Ons

Accepted on 26 December 2026.

## Context

An iced latte, a latte and a vanilla latte were three drinks. Their ratings and cafes were split, so each was further
from the 3 people that a score needs.

## Decision

48 drinks. A drink is on the list only when people order it by name and no add-on makes it from another one. Iced, oat milk or an
extra shot are add-ons on a cup, and the rating is for the drink. The list is in the code.

## Considered

- **A drink for every variation.** More exact, with too few ratings for each.
- **The list in the database.** Nobody changes it between versions, and each drink also needs words in two languages and a drawing
  of its glass.

## Consequences

- Recipes, cups, menus and cafes all point to the same drink, so each leads to the others.
- Names that people type are read as a drink and its add-ons.
- A new drink needs a new version of both repositories.
