# Klang Valley and Near Me

## Problem

Two gaps showed once people added cafes:

- A cafe outside Klang Valley was only refused with the position of a phone. With a Google link or a typed address it was accepted into
  any area, and could then rank there.
- A cafe without a position never shows for "near me". [Spec 013](../013-add-cafe-from-link/prd.md) does not keep Google's positions, so
  this was every cafe added from a link.

## What changes

**Klang Valley only**

- `POST /me/places/from-link` answers with `isOutside: true` when the pin in the link is more than 9 km from every area, or, without a
  pin, when the address only has postcodes of other places. The area is then empty.
- `POST /me/places` refuses such a position or postcode with `400`.
- Klang Valley is postcodes 40 to 48, 50 to 60, 62 to 64 and 68. A name or address without a postcode does not tell, so it is accepted.

**Near me**

- A place that is added with an address and no position gets the middle of its street from OpenStreetMap. The street must be at most 2 km
  long, so the position is at most 1 km off.
- Its distance is given in half kilometres, never as "under 100 m".
- The position of a person who stands there still counts more. Without an answer from the map the place is added without a position.
- `find-positions` lists what it finds for the places that have none yet, and `find-positions save` saves it.

## The data

A place has one new value, `IsStreetPosition`. It tells a middle of a street from a real position, which matters twice: two places are
"the same" within 150 metres only with real positions, and the open list of places leaves the others out.

## Not included

- Positions from Google, for the reasons in spec 013
- Moving a place to another area
- Places in other states
