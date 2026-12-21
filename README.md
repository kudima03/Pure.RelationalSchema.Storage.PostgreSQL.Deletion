# Pure.RelationalSchema.Storage.PostgreSQL.Deletion

PostgreSQL row deletion for the **Pure** relational schema ecosystem — `DELETE` decorators over `Pure.RelationalSchema.Storage.PostgreSQL.Querying` datasets.

[![.NET build & test](https://github.com/kudima03/Pure.RelationalSchema.Storage.PostgreSQL.Deletion/actions/workflows/build-and-test.yml/badge.svg?branch=main)](https://github.com/kudima03/Pure.RelationalSchema.Storage.PostgreSQL.Deletion/actions/workflows/build-and-test.yml)
[![publish NuGet](https://github.com/kudima03/Pure.RelationalSchema.Storage.PostgreSQL.Deletion/actions/workflows/publish-nuget.yml/badge.svg?branch=main)](https://github.com/kudima03/Pure.RelationalSchema.Storage.PostgreSQL.Deletion/actions/workflows/publish-nuget.yml)
[![NuGet](https://img.shields.io/nuget/v/Pure.RelationalSchema.Storage.PostgreSQL.Deletion)](https://www.nuget.org/packages/Pure.RelationalSchema.Storage.PostgreSQL.Deletion)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

## Overview

`Pure.RelationalSchema.Storage.PostgreSQL.Deletion` deletes rows from a live PostgreSQL database through the storage abstractions defined in `Pure.RelationalSchema.Storage`. `PostgreSqlStoredSchemaDataSetWithDeletedRows` wraps any `IPostgreSqlStoredSchemaDataSet` (the usual implementation is `PostgreSqlStoredSchemaDataSet` from `Pure.RelationalSchema.Storage.PostgreSQL.Querying`) and, grouped by table, the cells that identify the rows to delete. One `DELETE` statement per table (per run of adjacent groupings of that table, see below) is executed lazily, the first time a table dataset of the result is accessed, and at most once. After that, the result exposes the wrapped dataset, so the remaining rows can be read back through the same `IStoredTableDataSet`.

The synchronous members (`TableSchema`, `ElementType`, `Expression`, `Provider`, `GetEnumerator`) run the statement synchronously. Enumerating a table dataset asynchronously (`await foreach`) runs it with `ExecuteNonQueryAsync` and the enumeration's `CancellationToken` when the connection is a `DbConnection` (synchronously otherwise), on the first `MoveNextAsync`, and then enumerates the wrapped dataset asynchronously. Whichever member runs the statement first, the others do not run it again. A statement that fails or is cancelled does not count as run: the next access runs it again.

`PostgreSqlStoredSchemaDataSetWithDeletedRows` and its table datasets have no value semantics: `Equals`, `GetHashCode` and `ToString` throw `NotSupportedException`, as in Pure.Primitives. None of them runs the `DELETE`, and the debugger does not show the table dataset properties that run it (`TableSchema`, `ElementType`, `Expression`, `Provider`), so logging or inspecting a dataset never deletes rows. Expanding the debugger's Results View of a table dataset enumerates it and therefore does run the `DELETE`.

Rows have no primary key, so a row to delete is described by **some of its cells**: each entry of a grouping is an `IEnumerable<KeyValuePair<IColumn, ICell>>`. A whole row can be passed as `row.Cells`, but an entry may hold only the cells the caller knows, for example the key columns. Every entry becomes one group of equalities joined by `AND`, and the groups are joined by `OR`:

```sql
DELETE FROM "<schema>"."<table>" WHERE ("<c1>" = 'v1' AND "<c2>" = 'v2') OR ("<c1>" = 'v3');
```

Matching works as follows:

- A stored row matches an entry when every cell of the entry equals the stored value of its column. Columns the entry does not mention are not compared.
- An entry holding a cell for every column matches whole rows, exactly as before.
- Entries of one table may name different columns; a stored row is deleted when it matches any of them.
- An entry with no cells matches every row, so it deletes **all rows of its table** (it renders as `(TRUE)`). This is also how the rows of a table without columns are deleted.
- Every matching stored row is deleted, not just one. An entry that matches nothing is a no-op; no error is raised for zero or many matches.
- Nothing is executed when a table's grouping has no entries.
- Duplicate entries are not removed; they repeat a condition in the `WHERE` clause and do not change the result. Wrapping the result again with the same entries deletes nothing more.
- Cells are rendered in the order they are supplied, entries in the order of the grouping.
- A cell whose column does not belong to the table is not checked by the package: it names a column the table does not have, so PostgreSQL rejects the statement (`42703 undefined_column`), nothing is deleted from that table, and every later access to that table dataset runs the statement again and throws the `PostgresException` again.
- Foreign keys are not handled by the package. Whatever the constraints created by `Pure.RelationalSchema.Storage.PostgreSQL.Creation` do with the `DELETE` (reject it or cascade) is the outcome.

The result exposes **only the tables present in the supplied groupings**, not every table of the wrapped dataset. This matches `PostgreSqlStoredSchemaDataSetWithInsertedRows` from the Insertion package.

A table may be supplied in more than one grouping (tables are compared by `TableHash`), and the groupings run in the order given:

- **Adjacent groupings of one table are merged.** They become one entry of the result with one `DELETE`, which removes every row that matches an entry of any of them, so a failure rolls back all of them.
- **Groupings separated by another table stay separate.** `[Parent 2, Child, Parent 1]` gives three entries with three statements, so the result can list a table more than once: `Keys`, `Values`, `Count` and enumeration have one entry per run of adjacent groupings, in the order given. Each entry runs only its own statement. Touching the entries in that order, for example with `foreach` over `Values`, runs the deletes in the order given: parent 2, then the child, then parent 1, which the child referenced, so the foreign key is never violated. A failure in a later statement does not undo the earlier ones.
- **The indexer knows each table once.** `this[table]`, `TryGetValue` and `ContainsKey` look a table up by `TableHash`. The table dataset they return runs every statement of that table in the order given, but not the statements of other tables in between: in the example, `dataSet[Parent]` touched before `dataSet[Child]` fails with the foreign key violation. A statement runs at most once, whether it is reached through its entry or through the indexer.

This package covers deletes only. Creating the tables, reading rows and inserting rows are handled by the related packages listed below. The tables must already exist with the hash-based names produced by `Pure.RelationalSchema.Storage.PostgreSQL.Creation`. Schema, table and column identifiers are the first 63 hexadecimal characters of the hashes from `Pure.RelationalSchema.HashCodes`, not the model names. The caller owns the `IDbConnection`: it must be opened before use, and this package never disposes it.

## Public API

| Type | Kind | Description |
|------|------|-------------|
| `PostgreSqlStoredSchemaDataSetWithDeletedRows` | record | Wraps an `IPostgreSqlStoredSchemaDataSet` and deletes, from the corresponding tables, the rows matching any of the supplied sets of cells; implements `IPostgreSqlStoredSchemaDataSet` |

The constructor is:

```csharp
public PostgreSqlStoredSchemaDataSetWithDeletedRows(
    IPostgreSqlStoredSchemaDataSet dataset,
    IEnumerable<IGrouping<ITable, IEnumerable<KeyValuePair<IColumn, ICell>>>> rows
)
```

It takes any `IPostgreSqlStoredSchemaDataSet`. The table-level decorator, `DeleteStatement` and the hashing and escaping helpers are internal. `IPostgreSqlStoredSchemaDataSet` comes from `Pure.RelationalSchema.Storage.PostgreSQL.Abstractions`; this package does not depend on Querying, Creation or Insertion.

## Dependencies

- [`Pure.RelationalSchema.Storage.PostgreSQL.Abstractions`](https://github.com/kudima03/Pure.RelationalSchema.Storage.PostgreSQL.Abstractions/tree/0.1.0-preview.0.2.1) — provides `IPostgreSqlStoredSchemaDataSet`
- [`Pure.RelationalSchema.Storage`](https://github.com/kudima03/Pure.RelationalSchema.Storage/tree/0.1.0-preview.9.0.0) — storage abstractions (`IStoredSchemaDataSet`, `IStoredTableDataSet`, `IRow`, `ICell`) that this package implements
- [`Pure.RelationalSchema.HashCodes`](https://github.com/kudima03/Pure.RelationalSchema.HashCodes/tree/4.0.0) — hash codes used to derive PostgreSQL object names
- [`Pure.Primitives.Abstractions`](https://github.com/kudima03/Pure.Primitives.Abstractions/tree/4.4.0) — base interfaces for primitive types (`IString`, `IBool`, etc.)
- [`Pure.Primitives`](https://github.com/kudima03/Pure.Primitives/tree/4.1.0) — concrete primitive type implementations
- [`Pure.Primitives.String.Operations`](https://github.com/kudima03/Pure.Primitives.String.Operations/tree/2.0.0) — string composition utilities used to build SQL statements
- [`Pure.Collections.Generic`](https://github.com/kudima03/Pure.Collections.Generic/tree/0.1.0-preview.4.0.0) — generic collection implementations (e.g. `OrderedDictionary` and `Dictionary<TKey1, TKey2, TValue>` with dual-key lookup)

## Target Frameworks

- .NET 8
- .NET 9
- .NET 10
- .NET 11

## Installation

```
dotnet add package Pure.RelationalSchema.Storage.PostgreSQL.Deletion
```

This package does not create tables, read rows or insert rows itself. The example below also uses `Pure.RelationalSchema.Storage.PostgreSQL.Creation` to create the tables, `Pure.RelationalSchema.Storage.PostgreSQL.Querying` for the wrapped dataset and `Pure.RelationalSchema.Storage.PostgreSQL.Insertion` to store the rows first; none of them is a dependency of this package.

## Usage

```csharp
using System.Data;
using Npgsql;
using Pure.Collections.Generic;
using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Schema;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.ColumnType;
using Pure.RelationalSchema.HashCodes;
using Pure.RelationalSchema.Storage;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Creation;
using Pure.RelationalSchema.Storage.PostgreSQL.Deletion;
using Pure.RelationalSchema.Storage.PostgreSQL.Insertion;
using Pure.RelationalSchema.Storage.PostgreSQL.Querying;
using Column = Pure.RelationalSchema.Column.Column;
using Schema = Pure.RelationalSchema.Schema.Schema;
using String = Pure.Primitives.String.String;
using Table = Pure.RelationalSchema.Table.Table;

IDbConnection connection = new NpgsqlConnection(connectionString);
connection.Open();

IColumn idColumn = new Column(new String("Id"), new IntColumnType());
IColumn nameColumn = new Column(new String("Name"), new StringColumnType());
ITable usersTable = new Table(new String("Users"), [idColumn, nameColumn], []);
ISchema schema = new Schema(new String("Shop"), [usersTable], []);

ISchema createdSchema = new PostgreSqlCreatedSchema(schema, connection);
_ = createdSchema.Tables.ToArray();

IPostgreSqlStoredSchemaDataSet dataSet =
    new PostgreSqlStoredSchemaDataSet(createdSchema, connection);

IRow alice = User("1", "Alice");
IRow bob = User("2", "Bob");
IRow carol = User("3", "Carol O'Brien");
IRow dave = User("4", "Dave");

IPostgreSqlStoredSchemaDataSet withInserted =
    new PostgreSqlStoredSchemaDataSetWithInsertedRows(
        dataSet,
        [new TableRows<IRow>(usersTable, [alice, bob, carol])]
    );

// Both decorators are lazy: the INSERT runs on first access to the table dataset.
_ = withInserted[usersTable].TableSchema;

// Alice is matched by all of her cells, Carol by her Id only. Dave is not stored,
// so his entry is a no-op.
IPostgreSqlStoredSchemaDataSet withDeleted =
    new PostgreSqlStoredSchemaDataSetWithDeletedRows(
        dataSet,
        [
            new TableRows<IEnumerable<KeyValuePair<IColumn, ICell>>>(
                usersTable,
                [
                    alice.Cells,
                    [
                        new KeyValuePair<IColumn, ICell>(
                            idColumn,
                            new Cell(new String("3"))
                        ),
                    ],
                    dave.Cells,
                ]
            ),
        ]
    );

foreach (IRow row in withDeleted[usersTable])
{
    Console.WriteLine(row.Cells[nameColumn].Value.TextValue); // Bob
}

IRow User(string id, string name)
{
    return new Row(
        new Dictionary<IColumn, IColumn, ICell>(
            [idColumn, nameColumn],
            column => column,
            column =>
                column == idColumn
                    ? new Cell(new String(id))
                    : new Cell(new String(name)),
            column => new ColumnHash(column)
        )
    );
}

// Rows are supplied grouped by table. LINQ's GroupBy cannot be used here: it hashes
// the key, and ITable implementations do not support GetHashCode.
internal sealed class TableRows<T> : IGrouping<ITable, T>
{
    private readonly IEnumerable<T> _rows;

    public TableRows(ITable key, IEnumerable<T> rows)
    {
        Key = key;
        _rows = rows;
    }

    public ITable Key { get; }

    public IEnumerator<T> GetEnumerator()
    {
        return _rows.GetEnumerator();
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
```

`GroupBy` cannot be used to group the rows: it hashes the key, and `ITable` implementations do not support `GetHashCode`, so supply your own `IGrouping<ITable, …>` as above. Every cell value is an `IString`, compared with the stored value after PostgreSQL coerces the quoted literal to the column type.

## Known limitations

- **Values are inlined.** Values are written as quoted string literals with embedded single quotes doubled; they are not sent as parameters, so do not pass untrusted input.
- **Rows are matched by value.** There is no way to delete only one of several stored rows that match the same entry.
- **An empty entry deletes the whole table.** An entry with no cells is not an error; it matches every row of its table.
- **Foreign columns are not checked.** A cell whose column is not part of the table fails in PostgreSQL, not in the package.
- **All entries of a run go into one statement.** Each run of adjacent groupings of a table gets a single `DELETE` holding every entry of those groupings. Very large batches produce very large SQL text.
- **Only supplied tables are exposed.** Tables of the wrapped dataset that have no grouping are not exposed by the result.

## Related packages

- `Pure.RelationalSchema.Storage.PostgreSQL.Creation` — creates the schema and tables this package deletes from
- `Pure.RelationalSchema.Storage.PostgreSQL.Querying` — reads rows from those tables; `PostgreSqlStoredSchemaDataSet` is the usual dataset to wrap
- `Pure.RelationalSchema.Storage.PostgreSQL.Insertion` — inserts rows into those tables
- `Pure.RelationalSchema.Storage.PostgreSQL.Abstractions` — provides `IPostgreSqlStoredSchemaDataSet`
