using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text;
using Pure.Primitives.Abstractions.String;
using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.Storage.Abstractions;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion;

/// <summary>
/// The rows of a stored table after its <see cref="DeleteStatement"/> ran. The
/// statement runs at most once per instance, on the first access of any member:
/// synchronously for the synchronous members, and on the first
/// <see cref="IAsyncEnumerator{T}.MoveNextAsync"/> of an asynchronous enumeration with
/// <see cref="DbCommand.ExecuteNonQueryAsync(CancellationToken)"/> when the connection
/// is a <see cref="DbConnection"/> (synchronously otherwise). Only a statement that
/// succeeded counts as run: one that failed or was cancelled runs again on the next
/// access. <see cref="Equals(PostgreSqlStoredTableDataSetWithDeletedRows?)"/>,
/// <see cref="GetHashCode"/> and <see cref="ToString"/> throw
/// <see cref="NotSupportedException"/> without running it.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The semaphore's wait handle is never created, so it holds "
        + "nothing that needs disposing."
)]
internal sealed record PostgreSqlStoredTableDataSetWithDeletedRows : IStoredTableDataSet
{
    private readonly IStoredTableDataSet _dataSet;

    private readonly IDbConnection _connection;

    private readonly IString _schemaName;

    private readonly IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>> _rows;

    private readonly SemaphoreSlim _deletion = new SemaphoreSlim(1, 1);

    private bool _rowsDeleted;

    public PostgreSqlStoredTableDataSetWithDeletedRows(
        IStoredTableDataSet dataSet,
        IDbConnection connection,
        IString schemaName,
        IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>> rows
    )
    {
        _dataSet = dataSet;
        _connection = connection;
        _schemaName = schemaName;
        _rows = rows;
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public ITable TableSchema => Deleted().TableSchema;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public Type ElementType => Deleted().ElementType;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public Expression Expression => Deleted().Expression;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public IQueryProvider Provider => Deleted().Provider;

    public IEnumerator<IRow> GetEnumerator()
    {
        return Deleted().GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public async IAsyncEnumerator<IRow> GetAsyncEnumerator(
        CancellationToken cancellationToken = default
    )
    {
        IStoredTableDataSet deleted = await DeletedAsync(cancellationToken);
        await foreach (IRow row in deleted.WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }

    public bool Equals(PostgreSqlStoredTableDataSetWithDeletedRows? other)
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
        Justification = "Replaces the generated PrintMembers, which reads the properties"
            + " and so would run the DELETE."
    )]
    private bool PrintMembers(StringBuilder builder)
    {
        throw new NotSupportedException();
    }

    private IStoredTableDataSet Deleted()
    {
        _deletion.Wait();
        try
        {
            if (!_rowsDeleted && _rows.Any())
            {
                using IDbCommand command = _connection.CreateCommand();
                command.CommandText = Statement();
                _ = command.ExecuteNonQuery();
            }
            _rowsDeleted = true;
        }
        finally
        {
            _ = _deletion.Release();
        }
        return _dataSet;
    }

    private async Task<IStoredTableDataSet> DeletedAsync(
        CancellationToken cancellationToken
    )
    {
        if (_connection is not DbConnection connection)
        {
            return Deleted();
        }
        await _deletion.WaitAsync(cancellationToken);
        try
        {
            if (!_rowsDeleted && _rows.Any())
            {
                await using DbCommand command = connection.CreateCommand();
                command.CommandText = Statement();
                _ = await command.ExecuteNonQueryAsync(cancellationToken);
            }
            _rowsDeleted = true;
        }
        finally
        {
            _ = _deletion.Release();
        }
        return _dataSet;
    }

    private string Statement()
    {
        return new DeleteStatement(_dataSet.TableSchema, _schemaName, _rows).TextValue;
    }
}
