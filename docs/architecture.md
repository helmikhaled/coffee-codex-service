# Coffee Codex Architecture

How the whole system fits together: the app in [coffee-codex-client](https://github.com/helmikhaled/coffee-codex-client) and
the API in this repository. The specs say what each feature does. This document says how the parts carry it.

**State of 27 December 2026.** Everything below is built and tested. It replaces a recipe library on Postgres, and
[Migration](#migration) shows the way from one to the other.

- **The model**: [coffee-codex.archimate.xml](architecture/coffee-codex.archimate.xml), in ArchiMate 3.1. Archi and other tools
  import it as an Open Exchange file. Every picture here is drawn from it, see [how to change it](architecture/README.md)
- **The decisions** behind it, with what else was considered: [decision records](adr/README.md)
- **The features**, with their status, code and tests: [index of specs](README.md)

![Business processes are served by the app, the app by the API, and both by Azure and Auth0](architecture/3-layers.svg)

In short:

1. The app runs in the browser. It holds no rules that matter for others: every permission is checked again in the API.
2. The API is one service. It keeps what one person writes together, so a save needs no locks.
3. What many people read is worked out beforehand by a worker inside the same API, and searched in memory.
4. Azure Storage holds all data. Auth0 holds all passwords and email addresses.

## Why it is built this way

![Drivers, goals, principles and requirements](architecture/1-motivation.svg)

The principles come from the manifesto in [SPEC.md](SPEC.md#guiding-principles). These shaped the architecture most:

| Principle or limit | What follows from it |
| --- | --- |
| We rank the drink, not the place | A score belongs to a drink at a cafe. A cafe has none |
| Real people, real cups | One confirmed email address is one person. A score needs 3 people |
| What we do not keep cannot leak | No email addresses, no positions, and pictures of cups are made on the phone |
| Free or low-cost hosting only | One small container, storage paid by use, and pages that are plain files |

## Who uses it

![Roles, services and processes](architecture/2-business.svg)

Each role can do everything that the one before it can.

| Role | Can | Checked by |
| --- | --- | --- |
| Visitor | Search, read, share, and log up to 30 cups that stay on the device | Nothing to check |
| Member | Keep a list that counts, share recipes and photos, add cafes, report | A valid Auth0 token |
| Moderator | Review recipes and photos, decide on reports, keep menus, leave out scores | `ModeratorOrAdmin` |
| Admin | Import cafes and change roles | `AdminOnly` |

Roles are in our own data and not in the token, so a change applies to the very next request
([decision 5](adr/0005-roles-in-our-own-data.md)). Everything that moderators and admins decide leaves a line in the
moderation log. Only the cafe import does not.

## The parts

![The parts of the app and the API, and the systems around them](architecture/4-application.svg)

### API

The projects follow Clean Architecture. References only point inwards, except that the API project starts everything.

| Project | Holds | May use |
| --- | --- | --- |
| [Domain](../src/CoffeeCodex.Domain) | Recipes, places, drinks, cups, profiles, reports | Nothing |
| [Application](../src/CoffeeCodex.Application) | Rules that need no storage, such as ranking and reading Google links, and the contracts | Domain, Shared |
| [Infrastructure](../src/CoffeeCodex.Infrastructure) | Storage, the worker, search, pictures and calls to other systems | Application |
| [API](../src/CoffeeCodex.API) | Addresses, sign-in and roles | Application, Infrastructure |
| [Shared](../src/CoffeeCodex.Shared) | The shape of a page of results | Nothing |

| Addresses | For | What |
| --- | --- | --- |
| `/recipes`, `/drinks`, `/add-ons`, `/areas`, `/search`, `/places`, `/cups/latest`, `/photos` | Everyone | Reading |
| `/share/{en or ms}/drinks/{drink}/{area}.jpg` | Chat apps | Preview pictures |
| `/me` | Members | Profile, cups, places, recipes, photos, answers and reports |
| `/mod` | Moderators | Every cafe and recipe, recipes to review, reports, scores from new accounts, menus |
| `/admin` | Admins | People and the cafe import |
| `/health`, `/version` | Operations | Whether it runs, and which version |

A local run describes every address at `/openapi/v1.json`.

### App

An Angular app without a server of its own. Its [architecture](https://github.com/helmikhaled/coffee-codex-client/blob/main/docs/architecture.md)
is in its repository.

### Other systems

| System | Used for | When it does not answer |
| --- | --- | --- |
| Auth0 | Signing in, and the name and confirmed address of a new member | Signed-in people go on until their token ends. A new member gets a name they can change |
| OpenStreetMap | The cafe import, and the street of one cafe, or the middle of its street or building | The import can be repeated, the street stays empty, and the nightly job looks again for missing positions |
| Google short links | The name of a cafe from a shared link. Only the redirect is read, never the page | The form is filled in by hand |
| Azure Communication Services | Sending sign-in codes for Auth0. Not connected yet | Google and a password still work |
| Google Analytics | Counting visits, as before the revamp | Nothing is lost |

## Data

![Business objects, the data that holds them, and the tables they are in](architecture/9-data.svg)

Each row holds its value as JSON. The partition decides what can be saved together, so it follows who writes.

| Table | Partition | Row | Holds |
| --- | --- | --- | --- |
| `Members` | profile id | `profile` | Name, role, and whether the scores count |
| | | `state` | The order of the list and today's counts. Every save changes it |
| | | `cup_…`, `photo_…`, `serves_…` | Cups, uploaded photos, and answers to "do they serve it?" |
| `Lookups` | `sub`, `email`, `handle` | hash, fingerprint or handle | The profile it leads to. Adding one that exists fails, which keeps them unique |
| `Catalogue` | `place`, `recipe`, `menu` | id | Cafes and recipes with their scores, and menus |
| | the first two | `_guard` | Changes with every new row, so two people cannot add the same cafe at once |
| `ReadModels` | `member` | profile id | What one person adds to scores, prices and counts |
| `Moderation` | `log_…` per month, `report`, `deleted` | | The log, open reports, and the ids of deleted accounts |

Photos are in the private container `photos`, nightly copies in `backups`, and the queue is `member-changes`. Drinks, add-ons,
areas, chains and quick notes are [lists in the code](../src/CoffeeCodex.Application/Places/StartingLists.cs).

Rules that the storage does not enforce, and the code does:

- **Nothing is half saved.** All rows of a save are in one partition and go in one batch, which holds up to 100. When one was
  changed since it was read, nothing is saved, and it starts again from reading. Deleting an account is the exception: it takes
  many batches, and asking again finishes one that stopped halfway.
- **Order is the truth.** Scores and ranks follow from the order of a list, so they are not stored and cannot disagree with it.
- **Read models can be thrown away.** `rebuild-read-models` makes them again from everyone's own rows.
- **Rows in the catalogue are emptied, not deleted**, because each copy of the API only fetches rows that changed.

## How it works

### Logging a cup

![From a reaction to a score that everyone sees](architecture/5-logging-a-cup.svg)

This is the CQRS part of the design. Writing touches only the person's own partition, so they see their list at once. Scores of
cafes and recipes follow about 5 to 10 seconds later, and up to 30 seconds after that on another copy of the API.

- **The message goes first.** It shows up 5 seconds after it was sent. If the API stops between sending and saving, the message
  finds nothing new. The other way around, a change could be forgotten.
- **Doing it twice is harmless.** The worker reads all cups of the person again, so messages may arrive twice or in any order.
- **A visitor's cups** stay on the device with the same ranking rules, and count for nothing until they sign in
  ([decision 7](adr/0007-log-first-sign-in-later.md)).

### Signing in

![From signing in to the check of a role](architecture/6-signing-in.svg)

The API checks the token against Auth0's keys. On the first visit it asks Auth0 for the name and the confirmed address, and makes
a profile. Someone who used Google before and uses a code now has the same address, and so the same profile
([decision 8](adr/0008-one-address-one-person.md)).

### Link previews

![From a build to a picture in a chat](architecture/7-link-previews.svg)

Chat apps read the HTML of a link and do not run the app. So each build writes a small page for every drink, area and recipe, and
the API draws the picture when a chat app asks for it ([decision 9](adr/0009-preview-pages-as-files.md)).

## Where it runs

![The nodes in Azure and around it](architecture/8-technology.svg)

- **Delivery.** A push to `main` runs the tests, works out the version from the commit messages, tags it and deploys. Nobody
  deploys by hand. The app is also built every night, for the previews.
- **No storage key exists.** The API signs in to storage as itself, with a managed identity.
- **The worker is not a separate service.** It sleeps when the API sleeps and catches up when it wakes. Several copies of the API
  can run: the queue gives each message to one of them, and a save based on old rows fails.
- **Locally** Azurite stands in for Azure Storage, and the tests use the real storage code on it.

## Qualities

| Quality | How | Where it is tested or measured |
| --- | --- | --- |
| Quick answers | Search and drink pages are answered from memory | [PlacesTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/PlacesTest.cs) for search, and [spec 018](specs/018-share-it/plan.md#results) has the load test of the pictures |
| No lost cups | A save happens completely or not at all, and is tried again | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs) |
| Fair scores | One person counts once, 3 make a score, and few raters are pulled toward the average | [RankingRulesTest](../tests/CoffeeCodex.RecipeListing.Tests/Application/RankingRulesTest.cs), [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs) |
| Privacy | A keyed fingerprint in place of the address, and an account that can be deleted completely | [EmailReaderTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/EmailReaderTest.cs), [AccountDeletionTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/AccountDeletionTest.cs) |
| Security | Roles checked in the API for every request, private photos, and no calls to addresses that people make up | [AuthenticationEndpointTest](../tests/CoffeeCodex.RecipeListing.Tests/Api/AuthenticationEndpointTest.cs), [GoogleLinkTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/GoogleLinkTest.cs) |
| Recovery | A copy of all tables every night, kept for 30 days. Restoring never brings a deleted account back | [CupServiceTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/CupServiceTest.cs), [AccountDeletionTest](../tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/AccountDeletionTest.cs) |

## Migration

![From the recipe library to Rank Every Cup, and what comes after](architecture/10-migration.svg)

The new site starts without recipes, see [decision 11](adr/0011-start-without-recipes.md). The old database had no accounts to move.
Each step waits for the owner's approval. [SPEC.md](SPEC.md#moving-what-exists) has the first plan, which still copied the recipes.

## Known limits

- **Search in memory** suits up to roughly 50,000 cafes, which is an estimate. There are about 2,400 today.
- **A new question needs a new read model**, such as the most popular drink of an area. There is no query for it.
- **Links between rows**, such as from a cup to its cafe, are kept right by the code and its tests, not by the storage.
- **Photos have no nightly copy.** Only the tables do.
- **Traces go nowhere yet.** OpenTelemetry records requests, but nothing collects them. Problems show in the log of the container.
- **3 new addresses can make a score.** Moderators see such scores in a list and can leave people out.
