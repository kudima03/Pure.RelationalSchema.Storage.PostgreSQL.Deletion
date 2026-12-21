using System.Collections;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text;
using Pure.Primitives.Abstractions.Bool;
using Pure.Primitives.Bool;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.Storage.Abstractions;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion;

/// <summary>
/// The rows of a stored table after its <see cref="DeleteStatement"/>s ran, one
/// <see cref="OnceExecutedStatements"/> per run of groupings, in the given order. Each
/// runs at most once, on the first access of any member: synchronously for the
/// synchronous members, and on the first
/// <see cref="IAsyncEnumerator{T}.MoveNextAsync"/> of an asynchronous enumeration with
/// <see cref="DbCommand.ExecuteNonQueryAsync(CancellationToken)"/> when the connection
/// is a <see cref="DbConnection"/> (synchronously otherwise). Only a statement that
/// succeeded counts as run: one that failed or was cancelled runs again on the next
/// access, and the later ones do not run before it succeeded.
/// <see cref="Equals(PostgreSqlStoredTableDataSetWithDeletedRows?)"/>,
/// <see cref="GetHashCode"/> and <see cref="ToString"/> throw
/// <see cref="NotSupportedException"/> without running them.
/// </summary>
internal sealed record PostgreSqlStoredTableDataSetWithDeletedRows : IStoredTableDataSet
{
    private readonly IStoredTableDataSet _dataSet;

    private readonly IEnumerable<OnceExecutedStatements> _runs;

    public PostgreSqlStoredTableDataSetWithDeletedRows(
        IStoredTableDataSet dataSet,
        IEnumerable<OnceExecutedStatements> runs
    )
    {
        _dataSet = dataSet;
        _runs = runs;
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public ITable TableSchema =>
        Executed().BoolValue
            ? _dataSet.TableSchema
            : throw new ArgumentException("Rows were not deleted.");

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public Type ElementType =>
        Executed().BoolValue
            ? _dataSet.ElementType
            : throw new ArgumentException("Rows were not deleted.");

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public Expression Expression =>
        Executed().BoolValue
            ? _dataSet.Expression
            : throw new ArgumentException("Rows were not deleted.");

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public IQueryProvider Provider =>
        Executed().BoolValue
            ? _dataSet.Provider
            : throw new ArgumentException("Rows were not deleted.");

    public IEnumerator<IRow> GetEnumerator()
    {
        return Executed().BoolValue
            ? _dataSet.GetEnumerator()
            : throw new ArgumentException("Rows were not deleted.");
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public async IAsyncEnumerator<IRow> GetAsyncEnumerator(
        CancellationToken cancellationToken = default
    )
    {
        IAsyncEnumerable<IRow> rows = (await ExecutedAsync(cancellationToken)).BoolValue
            ? _dataSet
            : throw new ArgumentException("Rows were not deleted.");
        await foreach (IRow row in rows.WithCancellation(cancellationToken))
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

    private IBool Executed()
    {
        foreach (OnceExecutedStatements run in _runs)
        {
            _ = run.Executed();
        }

        return new True();
    }

    private async Task<IBool> ExecutedAsync(CancellationToken cancellationToken)
    {
        foreach (OnceExecutedStatements run in _runs)
        {
            _ = await run.ExecutedAsync(cancellationToken);
        }

        return new True();
    }
}
