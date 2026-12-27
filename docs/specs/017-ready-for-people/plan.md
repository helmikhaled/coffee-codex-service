# Ready For People Plan

- `CheckIn.QuickNotes` is a list of `QuickNote`, checked in `CupService` and carried through the import.
- `Reports` keeps one row for each person and thing in the `Moderation` table. `ReportService` holds the rules.
- `AccountDeletion` works from the outside in: recipes, cafes, reports, handle, then the person's own rows, and the sign-in last. The
  profile and state go in the first batch, so a save at the same moment fails.
- Rows in the catalogue and read models are emptied instead of deleted, because copies of the API only fetch changed rows.
