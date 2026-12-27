# Make It or Find It Plan

- `StartingLists.FindDrink` matches a recipe's title, then what it tastes like, with the longest drink name found in it.
- `Contribution` also holds each person's score per drink and latest cups. `ReadModelBuilder` turns the scores into
  `Place.Drinks`. Run `rebuild-read-models` once, to fill them for cups that were logged earlier.
- `CatalogSearch` answers both new requests from memory.
- `SamePlace` holds the rule for copies. `CupService.AddPlaceAsync` checks it before asking about similar names.
