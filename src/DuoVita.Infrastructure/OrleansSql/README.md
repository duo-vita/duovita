# Orleans ADO.NET PostgreSQL scripts

These are the **official** Orleans provider scripts, committed unchanged as embedded resources so the
API and the migrations image can install the schema without network access.

- Source repository: https://github.com/dotnet/orleans
- Pinned tag: `v10.4.2` (matches `Microsoft.Orleans.*` 10.4.2 in `Directory.Packages.props`)
- Retrieved: 2026-12-19

| File | Upstream path |
|---|---|
| `PostgreSQL-Main.sql` | `src/AdoNet/Shared/PostgreSQL-Main.sql` |
| `PostgreSQL-Clustering.sql` | `src/AdoNet/Orleans.Clustering.AdoNet/PostgreSQL-Clustering.sql` |
| `PostgreSQL-Persistence.sql` | `src/AdoNet/Orleans.Persistence.AdoNet/PostgreSQL-Persistence.sql` |
| `PostgreSQL-Reminders.sql` | `src/AdoNet/Orleans.Reminders.AdoNet/PostgreSQL-Reminders.sql` |

## Ordering and idempotency

`PostgreSQL-Main.sql` creates the `OrleansQuery` helper table and must run **before** the
clustering, persistence and reminders scripts. `OrleansSchemaInitializer` applies them in that order
and guards each script with a table-existence check, because the upstream scripts use
`CREATE TABLE` without `IF NOT EXISTS`. Re-running the initializer is a no-op.

Regression test: `tests/DuoVita.Grains.Tests/OrleansSchemaInitializerTests.cs` applies the
initializer twice against a real PostgreSQL container and asserts all official tables exist.
