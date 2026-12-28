# Addresses as Google Writes Them

## Problem

By 28 December people had added 323 cafes, and 63 had no position, so they did not show for "near me"
([spec 023](../023-klang-valley-and-near-me/prd.md)). Many of those streets are on the map, only written in another way:

- "Jalan Plumbum U 7/U" in an address from Google is "Jalan Plumbum U7/U" on the map
- "Jalan Jalil Perkasa 13 Arked Esplanad" goes on after the street without a comma
- "Lrg" is short for "Lorong"
- "13 Jalan Barat, Off, Jln Imbi" has a second street, which is on the map when the first is not

## What changes

- The question to the map leaves out the space after a single letter, and the words after the number of a street.
- "Lrg" becomes "Lorong", and a Chinese comma counts as a comma.
- When the first street gives nothing, the second one is tried, before any building. The time limit of 6 seconds stays.

The address of the cafe stays as people wrote it, and a street must still have exactly that name and be at most 2 km long.

## Not included

- A neighbourhood that goes on after a street without a number, such as "Jalan Dwitasik Dataran Dwitasik": it looks like a part of the name
- Streets that are not on the map
