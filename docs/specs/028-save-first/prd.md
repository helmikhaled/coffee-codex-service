# Save First, Compare Later

## Problem

- A cup was only saved after up to 3 questions about which cup was better. People thought it was saved before that, left, and lost it.
- A drink that is not on our list never showed among the latest cups, so the person who logged it thought that it went wrong.

## What changes

### Saving

- `POST /me/cups` takes `saveFirst`. The cup is then saved at once, in the middle of the cups with the same reaction, and the answer has
  both the saved cup and the first cup to compare it with.
- `PUT /me/cups/{id}/comparisons` takes every answer so far and moves the cup to where they put it. Each answer is saved, so people can
  stop after any of them. The questions and their limit stay as they are in [SPEC.md](../../SPEC.md).
- Without `saveFirst` nothing changes, for apps that are still open in a browser.

### Latest cups

- `GET /cups/latest` also gives drinks that are not on our list, with the name as it was typed and no `drinkSlug`.
- A name that looks like a link, an email address or a phone number is left out. So are typed names of people whom moderators left out of the
  ratings. Private cups and profiles stay out, as before.

## Trade-offs

- Nobody checks a typed name before it shows. Leaving the person out of the ratings takes their typed names away.
- A cup that nobody compared has a less exact score. That is better than no cup.

## After the release

Run `rebuild-read-models` once, so that typed drinks from before show too.
