# Who Serves It Plan

- `Menu` rows are in the catalogue table, partition `menu`. The key is the id of the cafe, or an id made from the chain's slug.
- `DrinkAnswer` rows are with the rest of a member's data, key `serves_{place}_{drink}`.
- `Contribution` also holds when each drink was last had at a place, and the person's answers. `ReadModelBuilder` turns them
  into `Place.Served`. Run `rebuild-read-models` once, to fill it for cups that were logged earlier.
- `CatalogSearch` joins cafes and menus in memory, so a chain's menu is saved once and not on each outlet.
- `import-menus <file>` loads a list of chain menus that was checked by hand.
