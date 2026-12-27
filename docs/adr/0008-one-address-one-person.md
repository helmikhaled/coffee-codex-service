# 8. One Confirmed Address Is One Person

Accepted on 26 December 2026. Replaces the rule that an account had to be 48 hours old and have 3 cups.

## Context

A score has to come from different people. Auth0 sees someone who uses Google today and a code by email tomorrow as two users. We
also do not want to hold email addresses.

## Decision

The API asks Auth0 for the address and whether it is confirmed. It keeps only a keyed fingerprint (HMAC) of it. The same fingerprint
leads to the same profile, however someone signs in, and scores count from the first cup.

## Considered

- **Waiting 48 hours and 3 cups.** Honest people saw nothing happen on their first day, and someone patient could wait.
- **Keeping the address.** Easier to work with, and one more thing that can leak.

## Consequences

- Without the key, nobody can test which addresses are in the data. The key must never change, or nobody is recognised.
- An address that is not confirmed never joins anything, because that would open the account of someone else.
- Known throwaway addresses can keep a list but do not count.
- 3 new addresses can still make a score. Moderators see those and can leave people out.
