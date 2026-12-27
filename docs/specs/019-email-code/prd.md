# Count With an Email Code

Status: the part before the launch is built, but not live. Auth0 and the mail service still need settings.

Rating a cup should count without a password or a Google account. An email address and a 6-digit code are enough.

## Scope

**Before the public launch**

- **Email code.** "Use my email" stands next to today's sign-in, which stays as it is. Type the address, type the code, done.
  The cup that was just logged, and the others on the device, move over.
- **One person, one account.** The same verified address is the same person, whether they used Google or a code.
- **Counts from the first cup**, instead of after 48 hours and 3 cups, once the address is verified.
- **Names.** People without a name get one such as "Taster 4821" and can change it.

**After the launch**

- A QR code for each cafe, which opens "Log a cup" with the cafe filled in.
- Moderators see when cups logged with that code are clearly kinder than the other cups of the cafe.

## One kind of account

The email code is not a smaller account. Everyone who verifies has the same one, with a list and a history. Only the words
differ: first "Make it count", with an email address, and then "Your list is saved too". Nobody has to choose, and nobody has
to sign up a second time to see their cups.

## Rules

- A cafe needs 3 different people for a drink before that drink has a score. A person counts once for a drink at a cafe,
  with their latest rating. Both rules exist already.
- An address that is not verified does not count. Addresses that differ only by "+something", or by dots at Gmail, are one
  person.
- Known throwaway addresses can sign in and keep a list, but do not count, and the page says so.
- When most people behind a score joined in the past 48 hours, moderators see it in a list. The score stays, because this is
  normal in the first weeks. A moderator can leave those cups out.
- No part of an email address is ever shown to others, not even the first letters.
- Ratings do not show who gave them. Only the author of a recipe has a name on the site.

## Acceptance Criteria

- Logging a cup and making it count takes an address and a code, and nothing else.
- It works inside the browsers of WhatsApp and Instagram on an iPhone and an Android phone.
- Someone who signed in with Google before and uses a code later finds their own list.
- Nobody reaches the account of someone else by typing their address without the code.
- A person who comes back the next day on an iPhone is still signed in.
- Our data holds a fingerprint of the address instead of the address, and deleting the account deletes it.
