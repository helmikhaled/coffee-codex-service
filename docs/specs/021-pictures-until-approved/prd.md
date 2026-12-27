# Pictures Until Approved

## Problem

On the first evening after the launch, all five recipes got new pictures. New pictures wait for a moderator, but the old ones were
deleted at once, so every recipe showed no picture at all until someone approved the new ones.

## What changes

- When the author of a live recipe replaces approved pictures, everyone keeps seeing the old ones until a moderator approves the
  new ones. Then the old ones are deleted.
- The author and moderators see the new pictures in the form and in the queue, as before.
- Pictures that are only taken off, with nothing new waiting, go at once. Someone who wants a picture gone does not wait.
- Rejecting the recipe hides it, as before, and deletes the old pictures.
- When a moderator saves the recipe in the form, its pictures count as seen. Before, the recipe left the queue and its new pictures
  stayed hidden for good.
- Someone who deletes their account and leaves their recipes behind leaves the pictures that everyone saw.

## Data

A recipe gets one optional list, `EarlierImages`: what everyone still sees while its replacements wait. It is empty for every recipe
that exists, so nothing has to be migrated.

## Not included

Letting changes to the text of a live recipe wait too. It still shows at once, and a moderator looks at it afterwards.
