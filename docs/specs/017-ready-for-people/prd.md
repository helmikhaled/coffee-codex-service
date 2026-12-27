# Ready For People

## Purpose

Before other people use Coffee Codex, they must be able to say what was good or wrong about a cup, trust us with their data, leave
when they want, and tell us when something is wrong.

## Scope

Included

- quick notes on a cup
- deleting an account
- reports, and a queue for moderators
- no overall score for a cafe

Not included

- showing what people say about a drink, which needs enough quick notes first
- exporting data
- correcting the name or address of a cafe from the queue

## Rules

- **Quick notes** are optional, at most 4 on a cup, from a fixed list: balanced, smooth, rich, great aroma, too sweet, too bitter, too
  sour, too strong, too weak, too milky, too hot, not hot enough. They say something about the drink, never about people. Others
  will only ever see totals.
- **No cafe score.** A drink at a cafe has a score. The cafe itself has none, in search or anywhere else.
- **Reports** come from members, 20 a day. Reporting the same thing again replaces the earlier report. Moderators see what was
  reported, not who did it.
  - A recipe is hidden after open reports from 3 people. Accounts under 48 hours old do not count, so nobody can hide a recipe
    with accounts made for it.
  - A cafe is never hidden by reports alone.
  - A moderator keeps the recipe or cafe, takes it down, or marks the cafe as closed. A recipe that is taken down goes back to its
    author with a reason. Every decision is logged.
- **Deleting an account** happens at once and cannot be undone:

  | What | What happens |
  | --- | --- |
  | Profile, handle, cups, notes, prices, answers, open reports | Deleted |
  | Photos | Deleted, except on live recipes that the person leaves for others |
  | Recipes | Emptied. The person can choose to leave the live ones, without their name |
  | Cafes they added | Stay, without saying who added them |
  | Ratings and counts | Worked out again without them, within seconds |
  | Backups | Gone within 30 days. Restoring one never brings the person back |
  | The sign-in in Auth0 | Stays. Signing in again starts an empty account |

  When it stops halfway, asking again finishes it.

## API

| Request | Answer |
| --- | --- |
| `POST /me/cups`, `POST /me/cups/import` with `quickNotes` | Saves them with the cup. `GET /me/cups` returns them |
| `DELETE /me?keepRecipes=true` | 204 |
| `POST /me/reports` with `target`, `targetId`, `reason`, `note` | 204, or 429 after 20 in a day |
| `GET /mod/reports` | What waits for a decision, hidden and most reported first |
| `POST /mod/reports/{target}/{id}` with `decision`, `reason` | 204, or 409 when someone else already decided |
| `GET /search` | No `rating`, `raters` or `sort` any more |

## Acceptance Criteria

- After deleting an account, no table or file holds anything the person wrote.
- A cup that is logged at the same moment is not left behind.
- One person reporting a recipe three times does not hide it.
