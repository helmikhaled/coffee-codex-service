# Documentation

Coffee Codex is built from specs. People decide what it should do and why, and write that down before any code. AI speeds up the
work after that.

## Where to start

| To see | Read |
| --- | --- |
| The whole design in a few minutes | [architecture.md](architecture.md), with an [ArchiMate model](architecture/README.md) behind it |
| Why it is the way it is | [Decision records](adr/README.md) |
| How one spec became a feature | [013 Add a cafe from a link](specs/013-add-cafe-from-link/prd.md): the spec, then the [code](../src/CoffeeCodex.Application/Places/GoogleLink.cs), then the [tests](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/GoogleLinkTest.cs) |
| What the revamp is about | [SPEC.md](SPEC.md), the build spec of "Rank Every Cup", and [where the code differs](#where-specmd-and-the-code-differ) |
| Where it started | [vision.md](vision.md), from before the first line of code |

## How a feature is made

1. **`prd.md`** says what it is for, what is in and out, the rules, and when it is done. It is written before the code.
2. **`plan.md`** says how, and what else was considered. Small features leave it out.
3. **`tasks.md`** lists the steps, ticked off as they are done.
4. **The code and its tests** follow, and the tests check the acceptance criteria.
5. **The architecture follows.** A feature that changes the design also changes the model, and adds a decision record.

A spec stays as it was when it was written. When a later decision replaces it, the list below says so.

## Specs

Built means that the code and its tests are in this repository.

| Spec | Status | Code | Tests |
| --- | --- | --- | --- |
| [001 App shell](specs/001-app-shell/prd.md) | Built | [Program.cs](../src/CoffeeCodex.API/Program.cs) | Every API test starts it |
| [002 Recipe listing](specs/002-recipe-listing/prd.md) | Built. Data moved to Azure Storage | [GetRecipes](../src/CoffeeCodex.Application/Recipes/Queries/GetRecipes) | [RecipeSummaryReaderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeSummaryReaderTest.cs) |
| [003 Recipe detail](specs/003-recipe-detail/prd.md) | Built. Data moved to Azure Storage | [GetRecipeDetail](../src/CoffeeCodex.Application/Recipes/Queries/GetRecipeDetail) | [RecipeDetailReaderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeDetailReaderTest.cs) |
| [004 Recipe images](specs/004-recipe-images/prd.md) | Built. Photos are private now, see [decision 6](adr/0006-private-photos.md) | [PhotosController](../src/CoffeeCodex.API/Photos/PhotosController.cs) | [PhotoServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/PhotoServiceTest.cs) |
| [005 Recipe filters](specs/005-recipe-filters/prd.md) | Built | [GetRecipes](../src/CoffeeCodex.Application/Recipes/Queries/GetRecipes) | [RecipesEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/RecipesEndpointTest.cs) |
| [006 Recipe search](specs/006-recipe-search/prd.md) | Built | [RecipeReader](../src/CoffeeCodex.Infrastructure/Recipes/RecipeReader.cs) | [RecipesEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/RecipesEndpointTest.cs) |
| [007 Random recipe](specs/007-random-recipe/prd.md) | Built | [GetRandomRecipe](../src/CoffeeCodex.Application/Recipes/Queries/GetRandomRecipe) | [RecipeRandomReaderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeRandomReaderTest.cs) |
| [008 Recipe views](specs/008-recipe-views/prd.md) | Built, but the new app no longer counts views. Cups brewed at home took their place | [RecordRecipeView](../src/CoffeeCodex.Application/Recipes/Commands/RecordRecipeView) | [RecipeViewRecorderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeViewRecorderTest.cs) |
| [009 Authentication](specs/009-authentication/prd.md) | Built. Extended by 019 | [Authentication](../src/CoffeeCodex.API/Authentication) | [AuthenticationEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/AuthenticationEndpointTest.cs) |
| [010 Admin recipes](https://github.com/helmikhaled/coffee-codex-service/blob/d2a2780/docs/specs/010-admin-recipes/prd.md) | One of the first twelve. Never built, and replaced by the next one | | |
| [010 User access](specs/010-user-access/prd.md) | Replaced by three roles, see [decision 5](adr/0005-roles-in-our-own-data.md) | [Profiles](../src/CoffeeCodex.Application/Profiles) | [ProfileEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/ProfileEndpointTest.cs) |
| [011 Image upload](specs/011-image-upload/prd.md) | Replaced by photos from members, see [SPEC.md](SPEC.md#contribution-moderation-and-privacy-rules) | [PhotoService](../src/CoffeeCodex.Infrastructure/Photos/PhotoService.cs) | [PhotoServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/PhotoServiceTest.cs) |
| [012 Tags](specs/012-tags/prd.md) | Partly built: recipes can be filtered by tag, but the form for recipes has no tags | [RecipeReader](../src/CoffeeCodex.Infrastructure/Recipes/RecipeReader.cs) | [RecipesEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/RecipesEndpointTest.cs) |
| [Rank Every Cup](SPEC.md) | Steps 1 to 4 built, except public profiles, following, badges and data export. Later steps partly | [CupService](../src/CoffeeCodex.Infrastructure/Cups/CupService.cs), [RankingRules](../src/CoffeeCodex.Application/Cups/RankingRules.cs), [Storage](../src/CoffeeCodex.Infrastructure/Storage) | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs), [RankingRulesTest](../tests/CoffeeCodex.RecipeListing.Tests/Application/RankingRulesTest.cs) |
| [013 Add a cafe from a link](specs/013-add-cafe-from-link/prd.md) | Built | [GoogleLinkReader](../src/CoffeeCodex.Infrastructure/Places/GoogleLinkReader.cs) | [GoogleLinkTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/GoogleLinkTest.cs) |
| [014 Make it or find it](specs/014-make-it-or-find-it/prd.md) | Built. Order of cafes replaced by 016 | [CatalogSearch](../src/CoffeeCodex.Infrastructure/Places/CatalogSearch.cs) | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs) |
| [015 Who serves it](specs/015-who-serves-it/prd.md) | Built | [MenuService](../src/CoffeeCodex.Infrastructure/Places/MenuService.cs) | [MenuServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/MenuServiceTest.cs) |
| [016 One drink list](specs/016-one-drink-list/prd.md) | Built | [StartingLists](../src/CoffeeCodex.Application/Places/StartingLists.cs) | [DrinkListTest](../tests/CoffeeCodex.RecipeListing.Tests/Application/DrinkListTest.cs) |
| [017 Ready for people](specs/017-ready-for-people/prd.md) | Built | [ReportService](../src/CoffeeCodex.Infrastructure/Moderation/ReportService.cs), [AccountDeletion](../src/CoffeeCodex.Infrastructure/Profiles/AccountDeletion.cs) | [ReportServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/ReportServiceTest.cs), [AccountDeletionTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/AccountDeletionTest.cs) |
| [018 Share it](specs/018-share-it/prd.md) | First part built, to be tried in real chat apps once it is live | [DrinkCards](../src/CoffeeCodex.Infrastructure/Share/DrinkCards.cs) | [DrinkCardsTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/DrinkCardsTest.cs), [ShareEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/ShareEndpointTest.cs) |
| [019 Email code](specs/019-email-code/prd.md) | First part built, waits for the mail service | [EmailReader](../src/CoffeeCodex.Infrastructure/Profiles/EmailReader.cs), [YoungScores](../src/CoffeeCodex.Infrastructure/Moderation/YoungScores.cs) | [EmailReaderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/EmailReaderTest.cs), [ProfileRepositoryTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/ProfileRepositoryTest.cs) |
| [020 Architecture model](specs/020-architecture-model/prd.md) | Built | [draw.mjs](../tools/architecture/draw.mjs) | It checks the model in the test workflow |
| [021 Pictures until approved](specs/021-pictures-until-approved/prd.md) | Built | [Recipe](../src/CoffeeCodex.Domain/Recipes/Recipe.cs), [RecipeService](../src/CoffeeCodex.Infrastructure/Recipes/RecipeService.cs) | [RecipeServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeServiceTest.cs), [AccountDeletionTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/AccountDeletionTest.cs) |
| [022 No daily limit for moderators](specs/022-no-daily-limit-for-moderators/prd.md) | Built | [CupService](../src/CoffeeCodex.Infrastructure/Cups/CupService.cs), [RecipeService](../src/CoffeeCodex.Infrastructure/Recipes/RecipeService.cs) | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs), [RecipeServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/RecipeServiceTest.cs) |
| [023 Klang Valley and near me](specs/023-klang-valley-and-near-me/prd.md) | Built | [KlangValley](../src/CoffeeCodex.Application/Places/KlangValley.cs), [StreetFinder](../src/CoffeeCodex.Infrastructure/Places/StreetFinder.cs), [StreetPositions](../src/CoffeeCodex.Infrastructure/Places/StreetPositions.cs) | [StreetFinderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/StreetFinderTest.cs), [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs) |
| [024 Find a cafe by its building](specs/024-find-by-building/prd.md) | Built | [StreetFinder](../src/CoffeeCodex.Infrastructure/Places/StreetFinder.cs), [NightlyJob](../src/CoffeeCodex.Infrastructure/ReadModels/NightlyJob.cs) | [StreetFinderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/StreetFinderTest.cs) |
| [025 Spaces in street names](specs/025-street-name-spaces/prd.md) | Built | [StreetFinder](../src/CoffeeCodex.Infrastructure/Places/StreetFinder.cs) | [StreetFinderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/StreetFinderTest.cs) |
| [026 Addresses as Google writes them](specs/026-address-spelling/prd.md) | Built | [StreetFinder](../src/CoffeeCodex.Infrastructure/Places/StreetFinder.cs) | [StreetFinderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/StreetFinderTest.cs) |
| [027 Overview for moderators](specs/027-admin-overview/prd.md) | Built | [Overview](../src/CoffeeCodex.Infrastructure/Moderation/Overview.cs), [PlaceModeration](../src/CoffeeCodex.Infrastructure/Moderation/PlaceModeration.cs) | [OverviewTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/OverviewTest.cs), [PlaceModerationTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/PlaceModerationTest.cs) |
| [028 Save first, compare later](specs/028-save-first/prd.md) | Built | [CupService](../src/CoffeeCodex.Infrastructure/Cups/CupService.cs), [TypedDrink](../src/CoffeeCodex.Application/Cups/TypedDrink.cs) | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs) |

## Where SPEC.md and the code differ

SPEC.md was written first and covers more than the first release.

| SPEC.md says | The code today |
| --- | --- |
| Recipes at `/brew` and `/brew/{name}` | `/recipes` and `/r/{id}` |
| Best cafes at `/area/{area}/{drink}` | `/drinks/{drink}/near/{area}` |
| The home page starts with a battle | It asks where the best cup of a drink is, see [014](specs/014-make-it-or-find-it/prd.md) and [015](specs/015-who-serves-it/prd.md) |
| The 8 old recipes are copied | The site starts without recipes, see [decision 11](adr/0011-start-without-recipes.md). They are [kept to read](first-recipes.md) |
| An earlier attempt is on the `revamp` branch | That branch was deleted on 27 December 2026 |
| Battles, the quiz, cafe pages, public profiles, following, badges, tags on cafes | Not built yet |

## Two repositories

Up to 019, the same number means the same feature in both repositories. The
[index of the app](https://github.com/helmikhaled/coffee-codex-client/blob/main/docs/README.md) goes on with its own.
