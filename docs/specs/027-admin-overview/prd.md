# Overview for Moderators

## Problem

Nobody could see all cafes and recipes together. To find a cafe without a position, or a recipe that nobody has brewed, someone had to
look into the storage.

## What changes

`GET /mod/overview/places` and `GET /mod/overview/recipes` give moderators and admins every cafe and recipe, whatever its status. Both
take a search, a column to sort by, a direction and a page, and work from the copies in memory. They change nothing.

With `attention=true` they give only what someone may want to look at. Each row says why:

| Reason | For | When |
| --- | --- | --- |
| `Reported` | Both | A report waits for a moderator |
| `Hidden` | Cafes | It is hidden |
| `NoPosition` | Cafes | It never shows for "near me" |
| `OutsideKlangValley` | Cafes | By the rule of [spec 023](../023-klang-valley-and-near-me/prd.md) |
| `MaybeTwice` | Cafes | Another cafe is the same by the rule that refuses a cafe that is already listed |
| `WaitsForApproval`, `NewPictures`, `Changed` | Recipes | It is in the queue of recipes to review |

A closed cafe is only there when it is reported. A recipe whose author deleted their account is not in the list.

**A new stored value.** What a person's cups add now also has the number of cups at each cafe. A row from before counts one cup a cafe until
that person logs again. `rebuild-read-models` counts them all at once.

**Read-only storage.** With `Storage__ReadOnly=true` a developer can look at the live data from their own computer. Only reading leaves
the computer, and the background work does not run. Whatever needs saving fails, such as a first sign-in.

## Not included

- Changing anything from the overview
- A warning for cafes without cups or recipes without brews: the site is new, so that is nearly all of them. Sort by the column instead.
