# Find a Cafe by Its Building

## Problem

[Spec 023](../023-klang-valley-and-near-me/prd.md) gives an added cafe the middle of its street, so that it shows for "near me". Of the
first 76 added cafes 8 got no position: their street is too long, not on the map, or not in the address. Their building mostly was on
the map. And a cafe that was added while the map did not answer stayed without a position until someone ran a command.

## What changes

- When the street gives nothing, the map is asked for the building: what comes after "@" in the name first, then the parts of the address
  that are not a unit, floor, postcode, street or town. At most two of them, because someone is waiting.
- A street or building only counts when its name on the map is exactly the same, in any of its languages. The map also answers with names
  that are spelled alike, such as the next street.
- The nightly job looks again for places without a position, 10 at random each night.
- The size limit stays 2 km, and so does everything else about these positions. `IsStreetPosition` is now also true for the middle of a
  building; the data does not change.

## Not included

- Guessing a building from a name that is only spelled alike. Such a cafe still shows when someone picks its area.
- Asking again when the address of a place changes
