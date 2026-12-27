# Make It or Find It

## Purpose

Recipes and cafe ratings were two separate halves. A drink joins them: every drink can be made at home, or found at a cafe
nearby that people rate well for it.

## Scope

Included

- link each recipe to the closest drink on a cafe menu
- cafes for a drink, best rated for that drink first, near a position or in an area
- the latest cups that people logged
- stop the same cafe from being added twice

Not included

- public profiles and following: the latest cups show no names
- pages for cafes and areas

## Rules

- **Rating of a drink at a cafe.** People who count toward ratings, their score for that drink there, pulled toward the average
  for that drink as if 5 more people had given it. Hidden below 3 people.
- **Cafes without a rating for the drink** come after the rated ones, best rated overall first, then nearest. Only the kinds of
  cafe that are likely to serve it are listed, and the app says that it has no rating for the drink there yet.
- **Nearby** is within 10 km. The position is sent in the body of the request, not in its address, and is not saved or logged.
- **Latest cups** are the last 3 of each person, for drinks on our list, at places and recipes that everyone can see. They never
  show who logged them, their note or their price. Private cups, and cups of private profiles, are left out.
- **Same cafe.** A cafe with the same name counts as already listed when it is within 150 metres, on the same street, or in the
  same area with nothing to tell them apart. Its area at the end of the name is ignored, so "Coffee Stain Bangsar" in Bangsar is
  "Coffee Stain". It cannot be added again, even after saying it is a different one. Outlets of a chain can, as one area may have
  several.

## API

| Request | Answer |
| --- | --- |
| `POST /drinks/{slug}/places` with `area`, or `latitude` and `longitude`, or neither | The drink, its cafes and its recipes |
| `GET /cups/latest` | Up to 12 cups, newest first |

`GET /recipes` and `GET /recipes/{id}` also give the `drink`. It is null when no drink on the list is close.
`POST /me/places` answers with `isSame` when the cafe is already listed.

## Acceptance Criteria

- Adding Coffee Stain Bangsar from its Google link a second time leads to the one that is there, whichever area is chosen.
- The recipe for a Cortado lists cafes rated for a cortado, best first, then others nearby.
- A private cup never shows among the latest cups. One that was public disappears when its owner makes their profile private.
