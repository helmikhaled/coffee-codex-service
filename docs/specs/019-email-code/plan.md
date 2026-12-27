# Count With an Email Code Plan

## Signing in

- Auth0 sends and checks the code (its passwordless email connection), so we never handle codes. The app opens it directly
  with the connection named, so nobody has to look for it on today's
  sign-in page.
- Google does not allow its sign-in inside the browsers of other apps. There, the email code comes first.
- Auth0's own mail sender is for testing only, at 10 emails a minute. A real mail service sends the codes from
  coffeecodex.my, which needs a few DNS records.
- Auth0 sees Google and a code as two users. The API reads the address and whether it is verified, and joins both to one
  profile. An address that is not verified never joins anything, because that would open someone else's account.
- Browsers that block cookies of other sites, such as Safari, can forget a sign-in that depends on Auth0's address. Sign-in
  under our own domain, or refresh tokens, solves it for every way of signing in.

## What we keep

- The profile holds a keyed fingerprint (HMAC) of the address, whether it is a throwaway address, and whether a moderator
  left the scores out. The fingerprint is enough to know that two sign-ins are one person, and a leaked table shows no
  address. The address itself stays in Auth0.
- The key is the setting `Accounts:EmailKey`. With another key, nobody is recognised by address any more, so it must not
  change.

## Findings from the first try

- Auth0 shows the code page only with its "Identifier First" setting. All apps of the Auth0 account share it, and with it
  today's sign-in page asks for the address first and the password on the next page.
- Staying signed in uses refresh tokens, which the API entry in Auth0 must allow ("Allow Offline Access").
- `auth.hasEmailCode` in the client is off in production until both are set.

## Counting

- `Counts` checks a verified address that is not on the throwaway list, in place of the 48 hours and the 3 cups.
- The throwaway list is a file in the repository, taken from a public list with a free licence.
- Reports keep the 48 hours, because 3 reports hide a recipe.
- The list of young scores is worked out when a moderator opens it.

## Cafe codes

- `/at/{code}` opens "Log a cup" for one cafe and marks the cup as `CafeCode`.
- The comparison needs at least 5 people on each side, and only moderators see it.
- A code can be photographed and passed on, so it proves nothing about being there. It is a hint for moderators only.

## Risks

- With 3 fresh addresses, someone can give a cafe a score on the first day. New scores are pulled toward the average of the
  drink, as if 5 more people had rated it, and moderators see them.
- Codes can land in spam while the domain is new.
- The mail service can run into its limit on a busy day. Google sign-in and logging without an account keep working.
- The first try in Auth0 must show that the code page works next to today's page.
