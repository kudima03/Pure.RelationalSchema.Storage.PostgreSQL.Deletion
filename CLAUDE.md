# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

All `dotnet` commands must be run from the `./src` directory.

```bash
dotnet restore
dotnet build --no-restore -warnaserror
dotnet format --verify-no-changes             # check code style (CI enforces this)
dotnet format                                 # auto-fix code style
dotnet test --no-build --verbosity normal     # run integration tests (requires Docker for Testcontainers)
dotnet tool restore && dotnet stryker --mutation-level Complete --break-at 86
dotnet pack --configuration Release -p:Version=<version> --output .
```

CI additionally passes `-p:AssemblyVersion` (pinned to the major) and `-p:FileVersion`; see `.github/workflows/publish-nuget.yml`. Stryker leaves a mutated assembly in `bin/`, so rebuild before running `dotnet test --no-build` after it.

## Architecture

This is the **deletion (write)** part of the PostgreSQL storage implementation for the Pure relational schema ecosystem. It has no public abstractions of its own — it provides one public decorator that implements `IPostgreSqlStoredSchemaDataSet` (from `Pure.RelationalSchema.Storage.PostgreSQL.Abstractions`). Creating tables, reading rows and inserting rows live in the sibling packages `Pure.RelationalSchema.Storage.PostgreSQL.Creation`, `Pure.RelationalSchema.Storage.PostgreSQL.Querying` and `Pure.RelationalSchema.Storage.PostgreSQL.Insertion`. The design deliberately mirrors Insertion so the two write packages stay symmetric.

**Dependencies:** `Pure.RelationalSchema.Storage.PostgreSQL.Abstractions` is the only package from this family that the library references. Tests additionally reference the published `Pure.RelationalSchema.Storage.PostgreSQL.Insertion` package to prove that rows written by Insertion (including `bytea` values) can be deleted. There is no dependency on `Querying` or `Creation`.

**Key relationships:**

- `PostgreSqlStoredSchemaDataSetWithDeletedRows` (public) wraps an `IPostgreSqlStoredSchemaDataSet` and, grouped by `ITable`, sets of cells (`IEnumerable<KeyValuePair<IColumn, ICell>>`, so `row.Cells` fits) that identify the rows to delete. Like the Insertion decorator, it exposes **only the tables present in the supplied groupings**, and passes `Connection` and `Schema` through from the wrapped dataset. Groupings run in the order given (owner's decision; merging every grouping of a table at its first position broke `[Parent 2, Child, Parent 1]` with a foreign key violation). The design is the same as in Updating. `MergedAdjacentGroupings` (internal, same code as in Updating) merges each run of adjacent groupings of one table (compared by `TableHash`) into one entry; groupings separated by another table stay separate. The constructor builds one `OnceExecutedStatements` per run, eagerly (so a table missing from the wrapped dataset throws `KeyNotFoundException` at construction). Enumeration, `Keys`, `Values` and `Count` list one table dataset per run, which runs only that run. The indexer, `ContainsKey` and `TryGetValue` use an `OrderedDictionary` built from a `Lookup` of the runs keyed by `TableHash`, whose table dataset runs every run of its table in order. Both share the same `OnceExecutedStatements` instances, so a run executes once whichever path reaches it.
- `PostgreSqlStoredTableDataSetWithDeletedRows` (internal) is the per-table decorator over one or more runs. Each run's `OnceExecutedStatements` holds one `DeleteStatement` for all the run's entries (built lazily from the wrapped dataset's `TableSchema` on first execution), or none when the run has no entries, so nothing is executed then. On first access of any member the table dataset executes its runs in order, then delegates every member to the wrapped `IStoredTableDataSet`. The synchronous members (`TableSchema`, `ElementType`, `Expression`, `Provider`, `GetEnumerator`) call `Executed()`, which runs `ExecuteNonQuery`. `GetAsyncEnumerator` is an async iterator: on the first `MoveNextAsync` it awaits `ExecutedAsync(token)`, which runs `DbCommand.ExecuteNonQueryAsync(token)` when the connection is a `DbConnection` (the synchronous path otherwise), then enumerates the wrapped dataset's `GetAsyncEnumerator(token)`.
- `OnceExecutedStatements` (internal, same code as in Updating) runs its statements as one command at most once, whichever of the sync and async paths comes first: a `SemaphoreSlim(1, 1)` guards an `_executed` flag that is set only after the command succeeded, so a failed or cancelled run (sync or async) is not recorded and the next access runs it again, and the later runs of a table do not run before it. `CA1001` is suppressed on the type because the semaphore's wait handle is never created. The `IDbCommand`/`DbCommand` is disposed (`await using` in the async path). Entries are not de-duplicated (a repeated condition does not change the result). The sibling write packages (Insertion, Updating, Upserting) use the same shape.
- Both records throw `NotSupportedException` from `Equals`, `GetHashCode`, `ToString` and a private `PrintMembers` that replaces the generated one, and the table decorator marks `TableSchema`, `ElementType`, `Expression` and `Provider` `[DebuggerBrowsable(Never)]`: those run the `DELETE`, so nothing but an explicit access may read them (same pattern as Creation and Destruction). `PostgreSqlStoredSchemaDataSetWithDeletedRowsObjectMethodsTests` checks against PostgreSQL that the seeded rows survive each of these calls.
- `DeleteStatement` (internal) builds `DELETE FROM "<schema>"."<table>" WHERE (<entry>) OR (<entry>) …;`. Rows have no primary key, so a row is matched by the supplied cells: `CellsConjunction` renders one entry as `("c1" = 'v1' AND "c2" = 'v2')`, or `(TRUE)` for an entry without cells, which deletes every row of the table on purpose; `CellEquality` renders one cell. Cells keep the supplied order and their column names come from `ColumnHash` of the cell's column, not from the table, so a column outside the table makes PostgreSQL fail with `42703` instead of being dropped silently (dropping it would widen the match). Every column is `NOT NULL`, so `=` is exact. Values are single-quoted text literals that PostgreSQL coerces to the column type; for `bytea` this matches how Insertion writes hex strings. The sibling `…PostgreSQL.Updating` package is meant to match rows by the same rule.
- `SingleQuoteEscapedString` (internal) doubles embedded `'`. Insertion's `InsertStatement` escapes on its own (as `E'…'` with backslashes doubled too); keep the escaping here.
- All SQL is composed as an `IString` value using `Pure.Primitives.String.Operations` combinators. Do not use string interpolation in library code.
- The caller owns the `IDbConnection`. It is shared with every other dataset using it, so no type here may dispose it (the `IDbCommand` is disposed).

**Naming convention:** the tables must already exist with hash-based names. Schema, table and column identifiers are the first 63 characters (PostgreSQL's identifier limit) of `HexString` over `SchemaHash` / `TableHash` / `ColumnHash` from `Pure.RelationalSchema.HashCodes`. This convention must match the Creation, Querying and Insertion packages, since it is the only contract between them and this one. `TrimmedHash` is deliberately duplicated in each repo rather than shared; it expects input of at least 63 characters (a 64-character SHA-256 hex string in practice).

**Testing:** Integration tests use `Testcontainers.PostgreSql` to spin up a real PostgreSQL instance per test class instance (`IAsyncLifetime`). `DatabaseFixture` creates the hash-named schema and three tables with raw SQL — one with bool/timestamp/int/bigint columns, one with text/numeric/`bytea` columns, and one with **no columns** — and seeds rows with `DatabaseFixture.Seed` (raw `INSERT`, quotes escaped; `DEFAULT VALUES` for the zero-column table). The wrapped dataset is the in-memory `Fakes/FakeStoredSchemaDataSet`, keyed by `TableHash` because `Table.GetHashCode()` throws. Deletes are observed with `SELECT count(*)` (`DatabaseFixture.RowCount`, optionally filtered by one column value), not by enumerating the decorator, whose enumeration passes through to the fake. The decorator is lazy, so touch a member first to trigger the delete (asynchronously: move the async enumerator, e.g. `ToArrayAsync`). `PostgreSqlStoredSchemaDataSetWithDeletedRowsAsyncTests` covers the async path: once-only across sync and async access, cancellation reaching the command (`DatabaseFixture.LockedTable` holds an `ACCESS EXCLUSIVE` lock from a second connection so the `DELETE` waits until the token cancels it), retry after a cancelled or failed run (`DatabaseFixture.SetLockTimeout`), and a connection that is not a `DbConnection` (`Fakes/NonDbConnection`). `PostgreSqlStoredSchemaDataSetWithDeletedRowsForeignKeyTests` creates its own hash-named schema with a parent table and a child table that references it (a real `REFERENCES` constraint) and checks the run order: `[Parent 2, Child, Parent 1]` deletes without `23503` when the entries are touched in list order (sync and async), each entry runs only its own run, the indexer runs only (and all) the runs of its table in order, each statement runs once across entries and indexer, and adjacent groupings run as one atomic statement.

- Groupings for deletion are `Fakes/CellsGrouping` (whole rows are passed as `row.Cells`); `Fakes/Grouping` holds `IRow`s for the Insertion package.
- `Fakes/RandomRowsForTable` snapshots each random value into a plain `String`; `RandomValueForColumnType` re-rolls on every `TextValue` read, so without the snapshot a seeded row and the row passed for deletion would differ. Materialize random rows (`[.. new RandomRowsForTable(table)]`) before seeding, because each enumeration produces new rows.
- `DeleteStatementTests` asserts the exact SQL text (mutation-testing targets) and uses 64-character schema/table names because `TrimmedHash` takes a fixed 63-character prefix.
- Non-generic enumeration is exercised through `Fakes/NonGenericItems`; `Cast<T>()` short-circuits when the source already implements `IEnumerable<T>` and would not call the non-generic `GetEnumerator`.
- On stored datasets use `.AsEnumerable()` with `Assert.Empty` / `Assert.Single`, because the bare overloads are ambiguous between `IEnumerable` and `IAsyncEnumerable`.

CI runs mutation testing via `dotnet-stryker` at `Complete` level with an 86% break threshold and requires >=99% line coverage (warning at 99%).

**CI style check:** the `Code style check by csharpier` step in `.github/workflows/build-and-test.yml` is commented out on purpose. csharpier wants `) { }` on one line for chained constructors with an empty body, while `dotnet format` (IDE0055 with `csharp_new_line_before_open_brace = all`) wants `{ }` on its own line, so both cannot pass on `PostgreSqlStoredSchemaDataSetWithDeletedRows.cs`. `dotnet format` is the authoritative check.

**Multi-targeting:** net8.0, net9.0, net10.0, net11.0. `IsAotCompatible` is `true` and the build must stay free of IL2026/IL3050 warnings. Do not use `AsQueryable()` in library code (annotated as trim/AOT-unsafe).

**Package validation:** `EnablePackageValidation = true`. `PackageValidationBaselineVersion` is set to the last published version (currently `0.1.0-preview.1.1.1`); update it after each release so breaking API changes fail the build. Package validation runs on `dotnet pack` only (CI's build-and-test does not pack), so a breaking change needs a `CompatibilitySuppressions.xml` before the release tag is pushed. Delete that file when the baseline is bumped past the break: suppressions that no longer match anything make `dotnet pack` fail with "Unnecessary suppressions found".

**Publishing:** triggered by pushing a semver tag matching `*.*.*`. The tag name becomes the `PackageVersion`. Packages are published to both GitHub Packages and NuGet.org.

## Code Style

Enforced via `.editorconfig` and `dotnet format --verify-no-changes` in CI:

- No `var` — always use explicit types
- No expression-bodied methods or constructors — properties, indexers, accessors, and lambdas may be expression-bodied
- File-scoped namespace declarations
- Private fields prefixed with `_` (underscore camelCase)
- No non-private instance fields
- `using` directives outside the namespace, System directives sorted first
- Max line length: 90 characters
- Braces on new lines (`csharp_new_line_before_open_brace = all`)
- No implicit object creation (`new()` without type) when the type is apparent

## Commit Messages

Do not mention Claude or AI assistance in commit messages.
