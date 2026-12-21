using System.Data;
using Npgsql;
using Pure.HashCodes.Abstractions;
using Pure.Primitives.String.Operations;
using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Schema;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.ColumnType;
using Pure.RelationalSchema.HashCodes;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests.Fakes;
using String = Pure.Primitives.String.String;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests;

using Column = Column.Column;
using Schema = Schema.Schema;
using Table = Table.Table;

public sealed record PostgreSqlStoredSchemaDataSetWithDeletedRowsForeignKeyTests
    : IAsyncLifetime,
        IDisposable
{
    private static readonly IColumn ParentId = new Column(
        new String("ParentId"),
        new IntColumnType()
    );

    private static readonly IColumn ChildParentId = new Column(
        new String("ChildParentId"),
        new IntColumnType()
    );

    private static readonly ITable Parent = new Table(
        new String("Parent"),
        [ParentId],
        []
    );

    private static readonly ITable Child = new Table(
        new String("Child"),
        [ChildParentId],
        []
    );

    private static readonly ISchema ForeignKeySchema = new Schema(
        new String("ForeignKey"),
        [Parent, Child],
        []
    );

    private DatabaseFixture? _fixture;

    [Fact]
    public void DeletesInterleavedGroupingsInGivenOrder()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        foreach (KeyValuePair<ITable, IStoredTableDataSet> pair in dataSet)
        {
            _ = pair.Value.TableSchema;
        }

        Assert.Equal(0, Count(Parent));
        Assert.Equal(0, Count(Child));
    }

    [Fact]
    public async Task DeletesInterleavedGroupingsInGivenOrderAsynchronously()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        foreach (IStoredTableDataSet tableDataSet in dataSet.Values)
        {
            _ = await tableDataSet.ToArrayAsync();
        }

        Assert.Equal(0, Count(Parent));
        Assert.Equal(0, Count(Child));
    }

    [Fact]
    public void ExposesEveryRunOfInterleavedGroupingsInGivenOrder()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        Assert.Equal([Parent, Child, Parent], dataSet.Keys);
        Assert.Equal(3, dataSet.Count);
        Assert.Equal(
            3,
            dataSet.Values.Distinct(ReferenceEqualityComparer.Instance).Count()
        );
    }

    [Fact]
    public void IndexerKnowsEveryTableOnce()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        Assert.True(dataSet.ContainsKey(Parent));
        Assert.True(dataSet.ContainsKey(Child));
        Assert.True(dataSet.TryGetValue(Parent, out IStoredTableDataSet? value));
        Assert.Same(dataSet[Parent], value);
        Assert.DoesNotContain(
            dataSet[Parent],
            dataSet.Values,
            ReferenceEqualityComparer.Instance
        );
    }

    [Fact]
    public void EntriesRunOnlyTheirOwnRun()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        _ = dataSet.Values.ElementAt(1).TableSchema;
        _ = dataSet.Values.Last().TableSchema;

        Assert.Equal(1, Count(Parent));
        Assert.Equal(0, Count(Child));
    }

    [Fact]
    public void IndexerRunsOnlyRunsOfItsTable()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        _ = dataSet[Child].TableSchema;

        Assert.Equal(2, Count(Parent));
        Assert.Equal(0, Count(Child));
    }

    [Fact]
    public void EntriesThenIndexerRunEveryStatementOnce()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();
        foreach (IStoredTableDataSet tableDataSet in dataSet.Values)
        {
            _ = tableDataSet.TableSchema;
        }
        Seed();

        _ = dataSet[Child].TableSchema;
        _ = dataSet[Parent].TableSchema;

        Assert.Equal(2, Count(Parent));
        Assert.Equal(1, Count(Child));
    }

    [Fact]
    public void IndexerThenEntriesRunEveryStatementOnce()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();
        _ = dataSet[Child].TableSchema;
        _ = dataSet[Parent].TableSchema;
        Seed();

        foreach (IStoredTableDataSet tableDataSet in dataSet.Values)
        {
            _ = tableDataSet.TableSchema;
        }

        Assert.Equal(2, Count(Parent));
        Assert.Equal(1, Count(Child));
    }

    [Fact]
    public void IndexerDeletesEveryRunOfTableWhenChildIsDeletedFirst()
    {
        IPostgreSqlStoredSchemaDataSet dataSet = Interleaved();

        _ = dataSet[Child].TableSchema;
        _ = dataSet[Parent].TableSchema;

        Assert.Equal(0, Count(Parent));
        Assert.Equal(0, Count(Child));
    }

    [Fact]
    public void IndexerRunsRunsOfTableInGivenOrder()
    {
        IPostgreSqlStoredSchemaDataSet dataSet =
            new PostgreSqlStoredSchemaDataSetWithDeletedRows(
                Stored(),
                [
                    new CellsGrouping(Parent, [Cells(ParentId, "2")]),
                    new CellsGrouping(Child, []),
                    new CellsGrouping(Parent, [Cells(ChildParentId, "1")]),
                ]
            );

        PostgresException exception = Assert.Throws<PostgresException>(() =>
            dataSet[Parent].TableSchema
        );

        Assert.Equal("42703", exception.SqlState);
        Assert.Equal(1, Count(Parent));
    }

    [Fact]
    public void DeletesAdjacentGroupingsOfOneTableInOneStatement()
    {
        IPostgreSqlStoredSchemaDataSet dataSet =
            new PostgreSqlStoredSchemaDataSetWithDeletedRows(
                Stored(),
                [
                    new CellsGrouping(Parent, [Cells(ParentId, "2")]),
                    new CellsGrouping(Parent, [Cells(ParentId, "1")]),
                ]
            );

        PostgresException exception = Assert.Throws<PostgresException>(() =>
            Assert.Single(dataSet).Value.TableSchema
        );

        Assert.Equal("23503", exception.SqlState);
        Assert.Equal(2, Count(Parent));
    }

    public void Dispose()
    {
        _fixture?.Dispose();
    }

    public Task DisposeAsync()
    {
        Dispose();
        return Task.CompletedTask;
    }

    public Task InitializeAsync()
    {
        _fixture = new DatabaseFixture();
        Execute($"CREATE SCHEMA \"{Trimmed(new SchemaHash(ForeignKeySchema))}\";");
        Execute(
            $"CREATE TABLE {Name(Parent)} (\"{Trimmed(new ColumnHash(ParentId))}\" "
                + "integer NOT NULL UNIQUE);"
        );
        Execute(
            $"CREATE TABLE {Name(Child)} (\"{Trimmed(new ColumnHash(ChildParentId))}\" "
                + $"integer NOT NULL REFERENCES {Name(Parent)} "
                + $"(\"{Trimmed(new ColumnHash(ParentId))}\"));"
        );
        Seed();
        return Task.CompletedTask;
    }

    private void Seed()
    {
        Execute($"INSERT INTO {Name(Parent)} VALUES (1), (2);");
        Execute($"INSERT INTO {Name(Child)} VALUES (1);");
    }

    private static IEnumerable<KeyValuePair<IColumn, ICell>> Cells(
        IColumn column,
        string value
    )
    {
        return [new KeyValuePair<IColumn, ICell>(column, new Cell(new String(value)))];
    }

    private static string Trimmed(IDeterminedHash hash)
    {
        return new HexString(hash).TextValue[..63];
    }

    private static string Name(ITable table)
    {
        return $"\"{Trimmed(new SchemaHash(ForeignKeySchema))}\"."
            + $"\"{Trimmed(new TableHash(table))}\"";
    }

    // Parent 2 is not referenced; Parent 1 is referenced by the only child row.
    private PostgreSqlStoredSchemaDataSetWithDeletedRows Interleaved()
    {
        return new PostgreSqlStoredSchemaDataSetWithDeletedRows(
            Stored(),
            [
                new CellsGrouping(Parent, [Cells(ParentId, "2")]),
                new CellsGrouping(Child, [Cells(ChildParentId, "1")]),
                new CellsGrouping(Parent, [Cells(ParentId, "1")]),
            ]
        );
    }

    private FakeStoredSchemaDataSet Stored()
    {
        return new FakeStoredSchemaDataSet(ForeignKeySchema, _fixture!.Connection, _ =>
            []
        );
    }

    private long Count(ITable table)
    {
        using IDbCommand command = _fixture!.Connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {Name(table)};";
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private void Execute(string sql)
    {
        using IDbCommand command = _fixture!.Connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }
}
