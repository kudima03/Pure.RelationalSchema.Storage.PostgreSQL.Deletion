using System.Collections;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Pure.Collections.Generic;
using Pure.Primitives.Abstractions.String;
using Pure.Primitives.String.Operations;
using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Schema;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.HashCodes;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Abstractions;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion;

/// <summary>
/// Deletes, from the tables of the wrapped dataset, the rows matching the supplied
/// entries, in the given order. Adjacent groupings of the same table (by
/// <see cref="TableHash"/>) are merged into one entry with one <c>DELETE</c>;
/// groupings of a table separated by another table stay separate entries. Each entry
/// runs only its own statement, so touching the entries in order runs the statements
/// in the given order. The indexer, <see cref="ContainsKey"/> and
/// <see cref="TryGetValue"/> know each table once and return a table dataset that runs
/// every statement of that table in the given order. The entries and the indexer
/// share the statements, so each runs at most once.
/// </summary>
public sealed record PostgreSqlStoredSchemaDataSetWithDeletedRows
    : IPostgreSqlStoredSchemaDataSet
{
    private readonly IReadOnlyCollection<KeyValuePair<ITable, IStoredTableDataSet>> _runs;

    private readonly IReadOnlyDictionary<ITable, IStoredTableDataSet> _tablesDatasets;

    public PostgreSqlStoredSchemaDataSetWithDeletedRows(
        IPostgreSqlStoredSchemaDataSet dataset,
        IEnumerable<IGrouping<ITable, IEnumerable<KeyValuePair<IColumn, ICell>>>> rows
    )
        : this(
            dataset,
            new TrimmedHash(new HexString(new SchemaHash(dataset.Schema))),
            rows
        )
    { }

    private PostgreSqlStoredSchemaDataSetWithDeletedRows(
        IPostgreSqlStoredSchemaDataSet dataset,
        IString schemaName,
        IEnumerable<IGrouping<ITable, IEnumerable<KeyValuePair<IColumn, ICell>>>> rows
    )
        : this(
            dataset,
            [
                .. new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>(
                    rows
                ).Select(run => new KeyValuePair<ITable, OnceExecutedStatements>(
                    run.Key,
                    new OnceExecutedStatements(
                        dataset.Connection,
                        new[] { run.Value }
                            .Where(entries => entries.Any())
                            .Select(entries => new DeleteStatement(
                                dataset[run.Key].TableSchema,
                                schemaName,
                                entries
                            ))
                    )
                )),
            ]
        )
    { }

    private PostgreSqlStoredSchemaDataSetWithDeletedRows(
        IPostgreSqlStoredSchemaDataSet dataset,
        IReadOnlyCollection<KeyValuePair<ITable, OnceExecutedStatements>> runs
    )
        : this(
            dataset.Schema,
            [
                .. runs.Select(run => new KeyValuePair<ITable, IStoredTableDataSet>(
                    run.Key,
                    new PostgreSqlStoredTableDataSetWithDeletedRows(
                        dataset[run.Key],
                        [run.Value]
                    )
                )),
            ],
            new OrderedDictionary<
                KeyValuePair<ITable, IStoredTableDataSet>,
                ITable,
                IStoredTableDataSet
            >(
                [
                    .. new Lookup<
                        KeyValuePair<ITable, OnceExecutedStatements>,
                        ITable,
                        OnceExecutedStatements
                    >(
                        runs,
                        run => run.Key,
                        run => run.Value,
                        table => new TableHash(table)
                    ).Select(table => new KeyValuePair<ITable, IStoredTableDataSet>(
                        table.Key,
                        new PostgreSqlStoredTableDataSetWithDeletedRows(
                            dataset[table.Key],
                            [.. table]
                        )
                    )),
                ],
                pair => pair.Key,
                pair => pair.Value,
                table => new TableHash(table)
            ),
            dataset.Connection
        )
    { }

    private PostgreSqlStoredSchemaDataSetWithDeletedRows(
        ISchema schema,
        IReadOnlyCollection<KeyValuePair<ITable, IStoredTableDataSet>> runs,
        IReadOnlyDictionary<ITable, IStoredTableDataSet> tablesDatasets,
        IDbConnection connection
    )
    {
        _runs = runs;
        _tablesDatasets = tablesDatasets;
        Connection = connection;
        Schema = schema;
    }

    public IDbConnection Connection { get; }

    public IStoredTableDataSet this[ITable key] => _tablesDatasets[key];

    public IEnumerable<ITable> Keys => _runs.Select(pair => pair.Key);

    public IEnumerable<IStoredTableDataSet> Values => _runs.Select(pair => pair.Value);

    public ISchema Schema { get; }

    public int Count => _runs.Count;

    public IEnumerator<KeyValuePair<ITable, IStoredTableDataSet>> GetEnumerator()
    {
        return _runs.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public bool ContainsKey(ITable key)
    {
        return _tablesDatasets.ContainsKey(key);
    }

    public bool TryGetValue(
        ITable key,
        [MaybeNullWhen(false)] out IStoredTableDataSet value
    )
    {
        return _tablesDatasets.TryGetValue(key, out value);
    }

    public bool Equals(PostgreSqlStoredSchemaDataSetWithDeletedRows? other)
    {
        throw new NotSupportedException();
    }

    public override int GetHashCode()
    {
        throw new NotSupportedException();
    }

    public override string ToString()
    {
        throw new NotSupportedException();
    }

    [SuppressMessage(
        "CodeQuality",
        "IDE0051",
        Justification = "Replaces the generated PrintMembers, so that printing never"
            + " reaches the table datasets, whose members run the DELETE."
    )]
    private bool PrintMembers(StringBuilder builder)
    {
        throw new NotSupportedException();
    }
}
