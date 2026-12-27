# Spaces in Street Names

## Problem

People write "Jalan SS21/58" and "Jalan SS 21/58". OpenStreetMap only knows the second, so a cafe with the first got no position and
did not show for "near me" ([spec 023](../023-klang-valley-and-near-me/prd.md)).

## What changes

The question to the map gets a space between the letters and the number of a section: SS, PJS, PJU, USJ, BU and BK. Names on the map are
compared in the same way. The address of the cafe stays as people wrote it.

## Not included

Other spelling mistakes in street names
