# 2. Azure Storage Instead of Postgres

Accepted on 26 December 2026.

## Context

The data is small: about 2,400 cafes, a few recipes, and the cups of each person. Nearly every write belongs to one person, and
nearly every read is the same for everyone. Hosting has to stay free or cheap, and a database server runs whether or not
someone visits.

## Decision

Keep everything in one Azure Storage account: tables for data, blobs for photos and backups, and a queue for work that can wait a
few seconds. What one person writes is in one partition, so it is saved completely or not at all.

## Considered

- **Staying on Postgres.** It gives joins, checks between tables and a typo-tolerant search. It also stays a server to run and pay
  for, with photos kept in the database or in a second place.

## Consequences

- No server to size, patch or connect to, and no password: the API signs in with its own identity.
- Questions across people cannot be asked with a query. They need a [read model](0003-read-models-in-the-background.md).
- Links between rows are checked by code and tests instead of the database.
- Saves use row versions instead of locks, and are tried again when someone else was first.
- Backups are our own work: every night all tables go to one file, and `restore` puts back what is missing.

More in [SPEC.md](../SPEC.md#data-in-azure-storage), "Data in Azure Storage".
