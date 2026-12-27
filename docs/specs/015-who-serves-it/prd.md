# Who Serves It

## Purpose

"Where is the best cortado near me?" only has an answer when we know which cafes serve a cortado. Cups that people logged,
menus and a yes or no from people who have been there combine into one answer for each cafe and drink.

## Scope

Included

- say for each cafe how we know that it serves the drink
- one menu for a whole chain, or for a single cafe, kept by moderators
- ask people about cafes we know nothing about

Not included

- menu photos sent by members, and reading them automatically
- prices from menus

## Rules

- **What counts**, strongest first: a rating by 3 people, a cup someone logged, someone who says yes, the menu.
- Only ratings decide which cafe is best. A menu only says that the drink is there.
- **Cafes we know nothing about** are never an answer. Up to 3 that are likely to serve the drink are listed apart, to ask about.
  A cafe whose menu we have, without the drink, is not asked about.
- **Chains.** An outlet that is only known from its chain's menu comes after every other cafe, and only the nearest one shows.
- **Not served anymore.** Two people, or one moderator, who say no after the last cup or yes take the cafe off the list for that
  drink. A later cup or yes brings it back.
- **Private cups**, and cups of private profiles, never show as "someone had it". They still count toward ratings.
- One answer per person for each cafe and drink; a new one replaces it. At most 50 answers a day. It needs an account, so that
  one person counts once.
- Moderators only tick drinks from our own list. We do not copy a menu's text or pictures.

## API

| Request | Answer |
| --- | --- |
| `POST /drinks/{slug}/places` | Each cafe also has `lastHadAt`, `hadBy`, `saidYes` and `menuCheckedAt`. `ask` lists the cafes to ask about |
| `PUT /me/serves` with `placeId`, `drinkId`, `serves` | Saves the person's answer |
| `GET /mod/menus` | Every chain, and the cafes that have a menu of their own |
| `PUT /mod/menus/{id}` with `drinks` and `source` | Saves the menu of a chain or cafe. No drinks means that we do not know the menu |

## Acceptance Criteria

- A cafe where someone logged a cortado yesterday comes before a chain outlet with a cortado on its menu.
- Ticking a drink for a chain lists its nearest outlet everywhere, without changing each outlet.
- One "no" does not take a cafe off the list. Two do.
- A private cup never makes a cafe show as "someone had it".
