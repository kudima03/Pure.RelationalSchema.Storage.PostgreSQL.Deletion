# Changelog

All notable changes to `Pure.RelationalSchema.Storage.PostgreSQL.Deletion` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0-preview.2.0.0] - 2026-12-21

### Changed

- **Breaking:** updated `Pure.RelationalSchema.HashCodes` to 4.0.0, whose hash values differ. Schema, table and column names are derived from these hashes, so this version looks for different PostgreSQL schema, table and column names than earlier versions: tables created with the old names are not found. Persisted hashes must be recomputed and existing objects renamed (see `Pure.RelationalSchema.Storage.PostgreSQL.Migration`).
- **Breaking:** updated `Pure.Collections.Generic` to 0.1.0-preview.4.0.0. Reading a table that was not supplied with the indexer of `PostgreSqlStoredSchemaDataSetWithDeletedRows` now throws `KeyNotFoundException` instead of `NotSupportedException`.
- **Breaking:** `PostgreSqlStoredSchemaDataSetWithDeletedRows` and the table datasets returned by its indexer now throw `NotSupportedException` from `Equals`, `GetHashCode` and `ToString`, as in Pure.Primitives. Before, `ToString` of a table dataset ran the `DELETE`, `Equals` returned `true` for the same instance and `false` for `null` or another type, and the other calls threw only incidentally, through a member. This also affects `==` and `!=` between two different instances and APIs that call `Equals` internally, such as `List<T>.Contains`.
- Updated `Pure.Primitives` to 4.1.0, `Pure.Primitives.String.Operations` to 2.0.0, `Pure.RelationalSchema.Storage` to 0.1.0-preview.9.0.0 and `Pure.RelationalSchema.Storage.PostgreSQL.Abstractions` to 0.1.0-preview.0.2.1.

### Fixed

- Calling `ToString` on a table dataset (`dataSet[table].ToString()`, also through string interpolation or logging), or inspecting one in the debugger, no longer runs the `DELETE`. The debugger no longer shows `TableSchema`, `ElementType`, `Expression` and `Provider`, which run it.
- A table supplied in more than one grouping no longer breaks the result (with `Pure.Collections.Generic` 0.1.0-preview.4.0.0 every member threw `ArgumentException` and nothing was deleted). The groupings run in the order given. Adjacent groupings of one table are merged into one entry with one `DELETE`. Groupings of one table that are separated by another table stay separate entries with separate statements. So touching the entries in order runs every delete in the order given, also when a delete relies on an earlier delete of another table, such as a foreign key in `[Parent 2, Child, Parent 1]`. The indexer returns a table dataset that runs all statements of its table in the order given. Previously each grouping ran its own `DELETE`, and `Count`, `ContainsKey`, `TryGetValue` and the indexer threw `NotSupportedException`.

## [0.1.0-preview.1.1.1] - 2026-12-10

### Changed

- Enumerating a table dataset asynchronously (`await foreach`) now runs the `DELETE` with `ExecuteNonQueryAsync` and the enumeration's `CancellationToken` when the connection is a `DbConnection`, instead of blocking on a synchronous call. Other connections still run it synchronously.

### Fixed

- A `DELETE` that failed or was cancelled no longer counts as run: the next access to the table dataset runs it again. The statement still runs at most once per dataset, whichever member reads it first.

## [0.1.0-preview.1.1.0] - 2026-11-11

### Added

- Support for .NET 11 (`net11.0` target framework).

### Changed

- Updated the Pure package dependencies to their .NET 11 releases.

## [0.1.0-preview.1.0.0] - 2026-11-05

### Changed

- **Breaking:** `PostgreSqlStoredSchemaDataSetWithDeletedRows` now takes the rows to delete as sets of cells, `IEnumerable<IGrouping<ITable, IEnumerable<KeyValuePair<IColumn, ICell>>>>`, instead of `IEnumerable<IGrouping<ITable, IRow>>`. Pass `row.Cells` to keep deleting whole rows.
- A stored row is deleted when every supplied cell of an entry equals its stored value, so a row can be identified by some of its cells (for example its key columns). Entries of one table may name different columns. The statement is now `DELETE … WHERE (c1 = v1 AND c2 = v2) OR (…)` instead of `WHERE (columns) IN (rows)`.
- An entry with no cells matches, and deletes, every row of its table. This also deletes rows of a table without columns, which used to be skipped.
- Supplied entries are no longer de-duplicated; duplicates do not change the result.
- A cell whose column does not belong to the table is no longer reported as `InvalidOperationException`; PostgreSQL rejects the statement with `PostgresException` (`42703`).

### Removed

- The dependency on `Pure.RelationalSchema.Storage.HashCodes`, which was only used to de-duplicate rows.

## [0.1.0-preview.0.4.0] - 2026-10-23

### Changed

- Bumped `Pure.Primitives.String.Operations` from 1.6.0 to 1.7.0.

## [0.1.0-preview.0.3.0] - 2026-10-22

### Changed

- Bumped `Pure.Primitives.String.Operations` from 1.5.1 to 1.6.0.

## [0.1.0-preview.0.2.0] - 2026-10-22

### Added

- Row deletion: `PostgreSqlStoredSchemaDataSetWithDeletedRows` wraps an `IPostgreSqlStoredSchemaDataSet` and lazily deletes rows grouped by table with one `DELETE … WHERE (columns) IN (rows)` statement per table. Rows are matched by all of their cells, duplicates in the input are ignored, and embedded single quotes in values are escaped.

### Changed

- Bumped `Pure.Primitives` from 3.6.5 to 3.7.0.
