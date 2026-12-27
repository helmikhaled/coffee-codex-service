# One Drink List Plan

- `StartingLists` holds the drinks and add-ons. `StartingLists.Read` turns typed text into both.
- `CheckIn.AddOns` keeps how a cup was ordered. Cups without it have none.
- `Recipe.Drinks` keeps what the author chose. When it is empty, the title says it, so older recipes need no change.
- `Contribution.RecipeScores` holds each person's score for a recipe. `ReadModelBuilder` turns them into `Recipe.CrowdScore`
  and `Recipe.Raters`. Run `rebuild-read-models` once, to fill them for cups that were logged earlier.
- `CatalogSearch` works out how sure we are when someone asks, as it depends on today's date.
