# Coffee Codex

Coffee Codex helps people in Klang Valley find good coffee and make it at home: search cafes, log and rank every cup, and
follow or share recipes. Live at [www.coffeecodex.my](https://www.coffeecodex.my).

This repository contains the **backend API** powering the Coffee Codex application.

The project is also a practical exploration of **human-led, AI-driven development**.

---

## From a Recipe Library to "Rank Every Cup"

![The home page asks where the best dirty latte in Klang Valley is, next to a glass of it](docs/home.jpg)

If you come from the blog, you know Coffee Codex as a small, curated library of recipes, open to invited people only:

- [When Code Is Cheap, Thinking Becomes the Bottleneck](https://www.rubberdux.dev/coffee-codex-when-code-is-cheap-thinking-becomes-the-bottleneck/), March 2026: the idea, and twelve specs before any code
- [Spec → Plan → Implement](https://www.rubberdux.dev/coffee-codex-spec-plan-implement-from-idea-to-execution/), April 2026: how each spec became a feature

Eleven of those specs are still here, as they were written. The twelfth, for recipes by admins only, made way for accounts for
everyone. In December 2026 the project got a wider goal: people who drink coffee help the
people who make it. So it now also finds cafes and ranks single cups, and anyone can take part. The [build spec](docs/SPEC.md) starts
with that reason, and the [decision records](docs/adr/README.md) say what changed in the design.

---

## Project Purpose

Modern AI tools can generate large amounts of code quickly.

However, without clear intent, this often leads to:

- inconsistent architecture
- unclear system boundaries
- unnecessary complexity

Coffee Codex is built using a different approach:

> Humans define intent.  
> AI accelerates execution.

Before writing code, the system is defined through structured documentation.

---

## See a Spec Become a Feature

A small example to follow from start to finish is **adding a cafe from a Google link**. The spec was written before any code:

1. [The spec](docs/specs/013-add-cafe-from-link/prd.md): what it does, its limits, and when it is done. Then the
   [plan](docs/specs/013-add-cafe-from-link/plan.md) and [tasks](docs/specs/013-add-cafe-from-link/tasks.md)
2. The code: [reading a link](src/CoffeeCodex.Application/Places/GoogleLink.cs) and
   [following it safely](src/CoffeeCodex.Infrastructure/Places/GoogleLinkReader.cs)
3. [The tests](tests/CoffeeCodex.RecipeListing.Tests/Infrastructure/GoogleLinkTest.cs), which check the same acceptance criteria

The larger "Rank Every Cup" revamp follows one [build spec](docs/SPEC.md), step by step, including what was decided on the way.
The [index of specs](docs/README.md) links every spec to its status, code and tests.

---

## Architecture

![Business processes are served by the app, the app by the API, and both by Azure and Auth0](docs/architecture/3-layers.svg)

[The architecture](docs/architecture.md) explains the design in ten views, drawn from one [ArchiMate model](docs/architecture/README.md).
[Decision records](docs/adr/README.md) say why it is built this way, and what else was considered.

---

## Technology Stack

Backend is built with:

- .NET 10 Web API
- Clean Architecture
- Azure Table Storage, Blob Storage and Queue Storage

---

## Repository Structure

```

docs/
  README.md         where to start, and every spec with its status
  vision.md         where it began
  SPEC.md           the build spec of the revamp
  architecture.md   the design today
  architecture/     ArchiMate model and its pictures
  adr/              decision records
  first-recipes.md  the recipes of the first version
  specs/            one folder for each feature
src/                API, Application, Domain, Infrastructure, Shared
tests/
tools/              local storage, and drawing the architecture

```

Each feature is defined as a **Product Requirement Document (PRD)**.

Example:

```

002-recipe-listing
003-recipe-detail
004-recipe-images

```

Every feature follows the same lifecycle:

```

PRD
↓
Plan
↓
Tasks
↓
Implementation

```

---

## Why the First Commit Has No Code

The initial commit intentionally contains only:

- product vision
- architecture decisions
- feature specifications

This reflects the philosophy behind the project:

Architecture and intent should exist **before implementation**.

---

## Run It Locally

You need the .NET 10 SDK and Node.js. Docker is not needed.

1. Start local storage and leave it running (the first time, run `npm ci` in `tools/local-storage`). It is Azurite,
   Microsoft's local copy of Azure Storage, and needs no Azure account:

   ```powershell
   npm --prefix tools/local-storage start
   ```

2. In another terminal, start the API on http://localhost:5078. It creates its tables when it starts:

   ```powershell
   dotnet run --project src/CoffeeCodex.API --launch-profile http
   ```

3. In a third terminal, fill the empty storage with cafes from OpenStreetMap. It only reads from there, and can take a few
   minutes. There are no recipes until someone shares one:

   ```powershell
   dotnet run --no-build --project src/CoffeeCodex.API --launch-profile http -- import-places
   ```

4. Start the client from the [coffee-codex-client](https://github.com/helmikhaled/coffee-codex-client) repository and open
   http://localhost:4201. You can search, read recipes and log cups without an account. Signing in adds sharing recipes,
   uploading photos and adding cafes.

To make yourself an admin locally, create `src/CoffeeCodex.API/appsettings.Local.json` (ignored by git) with your Auth0 user id:

```json
{ "Auth0": { "AdminSubjects": ["auth0|your-user-id"] } }
```

Run the tests with `dotnet test`. They start their own local storage, so they only need the `npm ci` from step 1.

On a server, set `Accounts__EmailKey` to a random text of at least 32 characters and never change it. It makes the
fingerprints of email addresses, and the API does not start without it.

To use a real storage account instead, set `Storage__Account` to its name and sign in with `az login`. You need the
Storage Table, Blob and Queue Data Contributor roles on it. Set `Storage__ReadOnly=true` as well to look at live data
without any chance to change it.

The plan for the "Rank Every Cup" revamp is in [docs/SPEC.md](docs/SPEC.md).

---

### Load data

These commands use the storage in the current settings, then stop. All are safe to repeat.

| Command | What it does |
| --- | --- |
| `import-places` | Adds and updates cafes in Klang Valley from OpenStreetMap. Deletes nothing. An admin can do the same from Admin, Cafes. Add a file name to read a saved answer instead |
| `import-menus <file>` | Saves chain menus that were checked by hand, in place of the ones we had. Changes nothing when the file has a mistake |
| `find-positions` | Lists the middle of the street or building for places without a position, from OpenStreetMap. With `save` after it, saves them |
| `rebuild-read-models` | Works out all ratings, usual prices and counts again |
| `back-up` | Saves all tables to the `backups` container, as happens every night |
| `restore <file name>` | Puts back rows that are missing. Rows that exist stay as they are |

```powershell
dotnet run --project src/CoffeeCodex.API --launch-profile http -- import-places
```

## Versioning

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/). On every push to `main`, the pipeline
runs the tests, works out the next semantic version from the commits, tags it (such as `v0.2.0`) and deploys it.

| Commit | Version change | Example |
| --- | --- | --- |
| `feat: ...` | minor | `feat: add cafe search` |
| `fix: ...` and anything else | patch | `fix: keep the menu open on tap` |
| `feat!: ...` or a `BREAKING CHANGE:` footer | major | `feat!: remove the old recipe API` |

What each version brought is in the [changelog](CHANGELOG.md). When a pull request is squashed, its title becomes the commit
message, so write the title the same way.
The deployed version is at `/version` and on the Docker image tag. A local run always says 1.0.0.

---

## Related Repository

Frontend client: [coffee-codex-client](https://github.com/helmikhaled/coffee-codex-client)

---

## Development Workflow

Each feature is implemented as a vertical slice.

Example progression:

```

001 app shell
002 recipe listing
003 recipe detail

```

AI tools are used to accelerate implementation **after the intent is clearly defined**.

---

## License

The code and the documents are under the [MIT License](LICENSE): use them, change them, and keep the notice. The name Coffee Codex, its
logo, and photos of drinks are not part of it. The font [Albert Sans](https://github.com/usted/Albert-Sans) is under the SIL Open Font
License, cafes come from [OpenStreetMap](https://www.openstreetmap.org/copyright) under the ODbL, and the list of throwaway email
domains is in the public domain (CC0).

---

## Follow the Journey

The development process and reasoning behind this project are documented in a series of technical posts on
[Rubber Dux](https://www.rubberdux.dev/author/helmikhaled/) exploring:

- intent-driven development
- AI-assisted engineering
- structured feature delivery

The repositories will evolve feature by feature.
