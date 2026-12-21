using System.Diagnostics;
using System.Reflection;
using System.Text;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests.Fakes;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests;

public sealed record PostgreSqlStoredSchemaDataSetWithDeletedRowsObjectMethodsTests
    : IAsyncLifetime,
        IDisposable
{
    private const int SeededRowsCount = 100;

    private DatabaseFixture? _fixture;

    private ITable? _table;

    private IRow[]? _rows;

    [Fact]
    public void ThrowsOnToStringWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() => DataSet().ToString());
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void ThrowsOnGetHashCodeWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() => DataSet().GetHashCode());
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void ThrowsOnEqualsWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() => DataSet().Equals(DataSet()));
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void ThrowsOnEqualsWithItself()
    {
        PostgreSqlStoredSchemaDataSetWithDeletedRows dataSet = DataSet();

        _ = Assert.Throws<NotSupportedException>(() => dataSet.Equals(dataSet));
    }

    [Fact]
    public void ThrowsOnEqualsWithNull()
    {
        _ = Assert.Throws<NotSupportedException>(() => DataSet().Equals(null));
    }

    [Fact]
    public void ThrowsOnEqualsWithAnotherType()
    {
        _ = Assert.Throws<NotSupportedException>(() => DataSet().Equals(new object()));
    }

    [Fact]
    public void ThrowsOnPrintMembersWithoutDeletingRows()
    {
        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
            () => PrintMembers(DataSet())
        );
        _ = Assert.IsType<NotSupportedException>(exception.InnerException);
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void TableDataSetThrowsOnToStringWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() => TableDataSet().ToString());
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void TableDataSetThrowsOnGetHashCodeWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() => TableDataSet().GetHashCode());
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void TableDataSetThrowsOnEqualsWithoutDeletingRows()
    {
        _ = Assert.Throws<NotSupportedException>(() =>
            TableDataSet().Equals(TableDataSet())
        );
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void TableDataSetThrowsOnEqualsWithItself()
    {
        PostgreSqlStoredTableDataSetWithDeletedRows dataSet = TableDataSet();

        _ = Assert.Throws<NotSupportedException>(() => dataSet.Equals(dataSet));
    }

    [Fact]
    public void TableDataSetThrowsOnEqualsWithNull()
    {
        _ = Assert.Throws<NotSupportedException>(() => TableDataSet().Equals(null));
    }

    [Fact]
    public void TableDataSetThrowsOnEqualsWithAnotherType()
    {
        _ = Assert.Throws<NotSupportedException>(() =>
            TableDataSet().Equals(new object())
        );
    }

    [Fact]
    public void TableDataSetThrowsOnPrintMembersWithoutDeletingRows()
    {
        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
            () => PrintMembers(TableDataSet())
        );
        _ = Assert.IsType<NotSupportedException>(exception.InnerException);
        Assert.Equal(SeededRowsCount, _fixture!.RowCount(_table!));
    }

    [Fact]
    public void TableDataSetDeletesRowsAfterObjectMethodsThrew()
    {
        PostgreSqlStoredTableDataSetWithDeletedRows dataSet = TableDataSet();
        _ = Assert.Throws<NotSupportedException>(dataSet.ToString);
        _ = Assert.Throws<NotSupportedException>(() => dataSet.GetHashCode());
        _ = Assert.Throws<NotSupportedException>(() => dataSet.Equals(dataSet));

        _ = dataSet.TableSchema;

        Assert.Equal(0, _fixture!.RowCount(_table!));
    }

    [Theory]
    [InlineData(nameof(IStoredTableDataSet.TableSchema))]
    [InlineData(nameof(IStoredTableDataSet.ElementType))]
    [InlineData(nameof(IStoredTableDataSet.Expression))]
    [InlineData(nameof(IStoredTableDataSet.Provider))]
    public void TableDataSetHidesPropertyFromDebugger(string property)
    {
        Assert.Equal(
            DebuggerBrowsableState.Never,
            typeof(PostgreSqlStoredTableDataSetWithDeletedRows)
                .GetProperty(property)!
                .GetCustomAttribute<DebuggerBrowsableAttribute>()!
                .State
        );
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
        _table = _fixture.Schema.Tables.First();
        _rows = [.. new RandomRowsForTable(_table)];
        _fixture.Seed(_table, _rows);
        return Task.CompletedTask;
    }

    private static object? PrintMembers(object dataSet)
    {
        return dataSet
            .GetType()
            .GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(dataSet, [new StringBuilder()]);
    }

    private PostgreSqlStoredSchemaDataSetWithDeletedRows DataSet()
    {
        IPostgreSqlStoredSchemaDataSet schema = new FakeStoredSchemaDataSet(
            _fixture!.Schema,
            _fixture.Connection,
            table => [.. new DefaultRowsForTable(table).Take(SeededRowsCount)]
        );
        return new PostgreSqlStoredSchemaDataSetWithDeletedRows(
            schema,
            [new CellsGrouping(_table!, _rows!.Select(x => x.Cells))]
        );
    }

    private PostgreSqlStoredTableDataSetWithDeletedRows TableDataSet()
    {
        return Assert.IsType<PostgreSqlStoredTableDataSetWithDeletedRows>(
            DataSet()[_table!]
        );
    }
}
