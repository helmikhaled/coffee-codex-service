# 7. Log First, Sign in Later

Accepted on 26 December 2026.

## Context

Most people are expected to come with a phone, and some do not feel like signing in. Their cups are what the site is for. Scores from people without an account cannot be trusted, though, because nothing stops one person from being ten.

## Decision

Anyone can log up to 30 cups. They stay on the device, get a score and a place on a list, and count toward nothing. Signing in moves
them into the account.

## Considered

- **An account before the first cup.** Simpler, but it asks before it gives.
- **Counting cups without an account.** One person could give a cafe a score alone.

## Consequences

- The ranking rules exist twice, in the API and in the app, with the same test cases.
- Cups live and die with the device until someone signs in. The app says that they are on this device only.
