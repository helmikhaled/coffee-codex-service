# 5. Roles in Our Own Data

Accepted on 26 December 2026. Replaces the approval of accounts in [spec 010](../specs/010-user-access/prd.md).

## Context

There are three roles: member, moderator and admin. Auth0 can put roles in the token, but a token stays valid for a while after a
role was taken away.

## Decision

Auth0 says who someone is. What they may do is on their profile in our own data, and the API reads it for every request that needs a
role. The first admin is named in a setting.

## Considered

- **Roles in the token.** One read less, but a moderator who lost the role could go on until the token ends.
- **Approving every new account**, as spec 010 planned. It made people wait before their first cup.

## Consequences

- A change of role applies to the very next request, and is written to the moderation log.
- Changing the sign-in service would not touch the roles.
- The app hides what someone cannot use, but only the API decides.
