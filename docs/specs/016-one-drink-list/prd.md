# One Drink List

## Purpose

People look for a drink by its name, and rate it wherever they have it. That only works when a drink is on the list once.
Before, an iced latte, a latte and a vanilla latte were three drinks, so their ratings and cafes were split.

## Scope

Included

- one list of 48 drinks, each with a few words about it in English and Malay
- add-ons on a cup, such as iced or oat milk
- recipes under a main drink and up to two more, ranked by people who brewed them
- a clearer order for cafes that serve a drink

Not included

- ratings from Google. Its terms do not allow storing them or mixing them with ours

## Rules

- **A drink has a place of its own** only when people order it by name and no add-on makes it from another drink. A caramel
  macchiato, a piccolo and a Hainan coffee are drinks of their own. An iced latte is a latte.
- **Add-ons** are optional, at most one of each group: hot or iced, milk, sweetness, extra shot, flavour and topping. The rating
  is for the drink. Logging the same drink at the same cafe with other add-ons replaces the earlier cup on the list.
- **Typed names** are read as a drink and its add-ons: "iced oat dirty latte" is a dirty latte, iced, with oat milk. A name on the
  list always wins, so a coconut americano is not an americano with coconut milk.
- **Old names** still work in addresses and in cups kept on a phone.
- **Recipes** of a drink: a score from people who brewed it first, once 3 people have rated it. Each person counts once, with
  the same rules as for cafes, and the author does not count. Then our own recipes, then the newest. Page views do not count.
- **Cafes** for a drink: those with a score for it first. Then by how sure we are that it is served, and the nearest first:
  1. someone had it in the last 90 days, or the cafe's own menu was checked in the last 6 months
  2. someone had it longer ago, two people say yes, or the cafe's own menu is older
  3. one person says yes, or it is on the menu of the chain

  Without a position, the newest information comes first instead. The cafe's rating for other drinks does not count.

## API

| Request | Answer |
| --- | --- |
| `GET /add-ons` | Every add-on, with its group and the words for it |
| `POST /me/cups`, `POST /me/cups/import` with `addOns` | Saves them with the cup. `GET /me/cups` returns them |
| `POST /me/recipes`, `PUT /me/recipes/{id}` with `drinks` | Up to 3 ids, the main drink first |
| `GET /recipes`, `GET /recipes/{id}` | Also `drinks`, `rating` and `raters` |
| `POST /drinks/{slug}/places` | Also `about` |

## Acceptance Criteria

- Logging "iced oat latte" shows a latte with both add-ons, and counts toward the latte of that cafe.
- A cafe where someone had the drink last week comes before a nearer outlet that is only known from its chain's menu.
- A recipe rated by 3 people comes before one of ours without ratings.
- `/drinks/iced-latte` shows the latte.
