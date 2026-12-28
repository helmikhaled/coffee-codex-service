# Overview for Moderators

## Problem

Nobody could see all cafes and recipes together. To find a cafe without a position, or a recipe that nobody has brewed, someone had to
look into the storage.

## What changes

`GET /mod/overview/places` and `GET /mod/overview/recipes` give moderators and admins every cafe and recipe, whatever its status. Both
take a search, a column to sort by, a direction and a page, and work from the copies in memory.

With `attention=true` they give only what someone may want to look at. Each row says why:

| Reason | For | When |
| --- | --- | --- |
| `Reported` | Both | A report waits for a moderator |
| `NoPosition` | Cafes | It never shows for "near me" |
| `OutsideKlangValley` | Cafes | By the rule of [spec 023](../023-klang-valley-and-near-me/prd.md) |
| `MaybeTwice` | Cafes | Another cafe is the same by the rule that refuses a cafe that is already listed |
| `WaitsForApproval`, `NewPictures`, `Changed` | Recipes | It is in the queue of recipes to review |

A closed or hidden cafe is only there when it is reported: someone has already decided. A recipe whose author deleted their account is not in the list.

### Putting a cafe right

`GET /mod/overview/places/{id}` gives one cafe and the ones that may be the same, with the metres between them. Moderators change it with:

| Request | What it does |
| --- | --- |
| `PUT /mod/places/{id}/status` | Shows it, marks it as closed, or hides it. With `sameAs`, the cafe that stays must still be shown, so that two moderators never hide both |
| `POST /mod/places/{id}/address/check` | Looks for the street or building on the map and saves nothing. Gives the middle and the name of what was found, or which names the map does not have, which streets are too long, and whether the map answered |
| `PUT /mod/places/{id}/address` | Saves the address, and the middle of its street when the moderator saw that it is right. An exact position stays, the middle of the old street does not |
| `PUT /mod/places/{id}/position` | Saves the exact position, in Klang Valley only: where someone at the cafe stands, or with `isTyped` what someone copied from a map |
| `PUT /mod/places/{id}/different/{otherId}` | Both are real, so they no longer count as `MaybeTwice` |

Each goes to the moderation log with what it was before, and none deletes anything. Address and position are only for cafes that people
added: the next import would undo them for the others.

### Stored values

A cafe has a list of the ones it is not the same as (`DifferentFrom`).

It also keeps whether its position was typed (`IsTypedPosition`). Such a position may come from another map, so the open list of places leaves
it out.

What a person's cups add now also has the number of cups at each cafe. A row from before counts one cup a cafe until
that person logs again. `rebuild-read-models` counts them all at once.

### Read-only storage

With `Storage__ReadOnly=true` a developer can look at the live data from their own computer. Only reading leaves
the computer, and the background work does not run. Whatever needs saving fails, such as a first sign-in.

## Not included

- Changing the name or the area of a cafe
- Moving cups from one cafe to another
- A warning for cafes without cups or recipes without brews: the site is new, so that is nearly all of them. Sort by the column instead.
