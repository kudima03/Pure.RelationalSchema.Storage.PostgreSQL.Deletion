using System.Data;
using Npgsql;
using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.ColumnType;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests.Fakes;
using String = Pure.Primitives.String.String;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests;

public sealed record PostgreSqlStoredSchemaDataSetWithDeletedRowsAsyncTests
    : IAsyncLifetime,
        IDisposable
{
    private const int StoredRowsCount = 100;

    private DatabaseFixture? _fixture;

    [Fact]
    public async Task AsynchronousEnumerationDeletesRowsOnce()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        _ = await dataSet.ToArrayAsync();
        Assert.Equal(0, _fixture.RowCount(table));
        _fixture.Seed(table, rows);
        _ = await dataSet.ToArrayAsync();

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task DoesNotDeleteBeforeFirstAsynchronousMove()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);

        await using IAsyncEnumerator<IRow> enumerator = Deletion(table, Cells(rows))[
            table
        ].GetAsyncEnumerator();

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task SynchronousAccessAfterAsynchronousEnumerationDoesNotDeleteAgain()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        _ = await dataSet.ToArrayAsync();
        _fixture.Seed(table, rows);
        _ = dataSet.TableSchema;
        _ = dataSet.ElementType;
        _ = dataSet.Expression;
        _ = dataSet.Provider;
        _ = dataSet.AsEnumerable().Count();

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task AsynchronousEnumerationAfterSynchronousAccessDoesNotDeleteAgain()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        _ = dataSet.Expression;
        _fixture.Seed(table, rows);
        _ = await dataSet.ToArrayAsync();

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task AsynchronousEnumerationDeletesNothingWhenNoRowsAreSupplied()
    {
        ITable table = _fixture!.Schema.Tables.First();
        _fixture.Seed(table, [.. new RandomRowsForTable(table)]);

        _ = await Deletion(table, [])[table].ToArrayAsync();

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task AsynchronousEnumerationFailsForCellOfColumnOutsideOfTable()
    {
        ITable table = _fixture!.Schema.Tables.First();
        ITable other = _fixture.Schema.Tables.ElementAt(1);
        _fixture.Seed(table, [.. new RandomRowsForTable(table)]);
        IStoredTableDataSet dataSet = Deletion(table, [[Cell(Text(other), "a")]])[table];

        _ = await Assert.ThrowsAsync<PostgresException>(async () =>
            await dataSet.ToArrayAsync()
        );
        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task CancellationReachesTheStatement()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        using (_fixture.LockedTable(table))
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource(
                TimeSpan.FromMilliseconds(500)
            );
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await dataSet.ToArrayAsync(cancellation.Token)
            );
        }

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task CancelledDeletionRunsAgainOnNextAsynchronousEnumeration()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        using (_fixture.LockedTable(table))
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource(
                TimeSpan.FromMilliseconds(500)
            );
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await dataSet.ToArrayAsync(cancellation.Token)
            );
        }
        _ = await dataSet.ToArrayAsync();

        Assert.Equal(0, _fixture.RowCount(table));
    }

    [Fact]
    public async Task FailedAsynchronousDeletionRunsAgainOnNextAccess()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        _fixture.SetLockTimeout(100);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        using (_fixture.LockedTable(table))
        {
            _ = await Assert.ThrowsAsync<PostgresException>(async () =>
                await dataSet.ToArrayAsync()
            );
        }
        _ = dataSet.TableSchema;

        Assert.Equal(0, _fixture.RowCount(table));
    }

    [Fact]
    public async Task FailedSynchronousDeletionRunsAgainOnNextAccess()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        _fixture.SetLockTimeout(100);
        IStoredTableDataSet dataSet = Deletion(table, Cells(rows))[table];

        using (_fixture.LockedTable(table))
        {
            _ = Assert.Throws<PostgresException>(() => dataSet.TableSchema);
        }
        _ = await dataSet.ToArrayAsync();

        Assert.Equal(0, _fixture.RowCount(table));
    }

    [Fact]
    public async Task AsynchronousEnumerationDeletesRowsOnceOverNonDbConnection()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] rows = [.. new RandomRowsForTable(table)];
        _fixture.Seed(table, rows);
        IStoredTableDataSet dataSet = new PostgreSqlStoredSchemaDataSetWithDeletedRows(
            Stored(new NonDbConnection(_fixture.Connection)),
            [new CellsGrouping(table, Cells(rows))]
        )[table];

        _ = await dataSet.ToArrayAsync();
        Assert.Equal(0, _fixture.RowCount(table));
        _fixture.Seed(table, rows);
        _ = await dataSet.ToArrayAsync();
        _ = dataSet.TableSchema;

        Assert.Equal(StoredRowsCount, _fixture.RowCount(table));
    }

    [Fact]
    public async Task AsynchronousEnumerationYieldsWrappedRows()
    {
        ITable table = _fixture!.Schema.Tables.First();
        IRow[] wrapped = [.. new DefaultRowsForTable(table).Take(3)];
        IStoredTableDataSet dataSet = new PostgreSqlStoredSchemaDataSetWithDeletedRows(
            new FakeStoredSchemaDataSet(
                _fixture.Schema,
                _fixture.Connection,
                _ => wrapped
            ),
            [new CellsGrouping(table, Cells(wrapped))]
        )[table];

        Assert.Equal(wrapped, await dataSet.ToArrayAsync());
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
        return Task.CompletedTask;
    }

    private static IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>> Cells(
        IEnumerable<IRow> rows
    )
    {
        return rows.Select(x => x.Cells);
    }

    private static KeyValuePair<IColumn, ICell> Cell(IColumn column, string value)
    {
        return new KeyValuePair<IColumn, ICell>(column, new Cell(new String(value)));
    }

    private static IColumn Text(ITable table)
    {
        return table.Columns.Single(x => x.Type is StringColumnType);
    }

    private PostgreSqlStoredSchemaDataSetWithDeletedRows Deletion(
        ITable table,
        IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>> rows
    )
    {
        return new PostgreSqlStoredSchemaDataSetWithDeletedRows(
            Stored(_fixture!.Connection),
            [new CellsGrouping(table, rows)]
        );
    }

    private FakeStoredSchemaDataSet Stored(IDbConnection connection)
    {
        return new FakeStoredSchemaDataSet(_fixture!.Schema, connection, _ => []);
    }
}
