using Pure.RelationalSchema.Abstractions.Column;
using Pure.RelationalSchema.Abstractions.Table;
using Pure.RelationalSchema.ColumnType;
using Pure.RelationalSchema.Storage.Abstractions;
using Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests.Fakes;
using String = Pure.Primitives.String.String;

namespace Pure.RelationalSchema.Storage.PostgreSQL.Deletion.Tests;

using Column = Column.Column;
using Table = Table.Table;

public sealed record MergedAdjacentGroupingsTests
{
    private static readonly IColumn Id = new Column(
        new String("Id"),
        new IntColumnType()
    );

    private static readonly ITable First = new Table(new String("First"), [Id], []);

    private static readonly ITable Second = new Table(new String("Second"), [Id], []);

    private static readonly IEnumerable<KeyValuePair<IColumn, ICell>> A = Cells("a");

    private static readonly IEnumerable<KeyValuePair<IColumn, ICell>> B = Cells("b");

    private static readonly IEnumerable<KeyValuePair<IColumn, ICell>> C = Cells("c");

    [Fact]
    public void YieldsNothingForNoGroupings()
    {
        Assert.Empty(
            new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([])
        );
    }

    [Fact]
    public void YieldsSingleGroupingAsIs()
    {
        KeyValuePair<ITable, IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>>> run =
            Assert.Single(
                new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([
                    new CellsGrouping(First, [A, B]),
                ])
            );

        Assert.Same(First, run.Key);
        Assert.True(run.Value.SequenceEqual([A, B]));
    }

    [Fact]
    public void MergesAdjacentGroupingsOfOneTableInGivenOrder()
    {
        KeyValuePair<ITable, IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>>> run =
            Assert.Single(
                new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([
                    new CellsGrouping(First, [A]),
                    new CellsGrouping(First, [B, C]),
                ])
            );

        Assert.Same(First, run.Key);
        Assert.True(run.Value.SequenceEqual([A, B, C]));
    }

    [Fact]
    public void MergesAdjacentGroupingsOfEqualTablesUnderFirstTable()
    {
        ITable equal = new Table(new String("First"), [Id], []);

        KeyValuePair<ITable, IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>>> run =
            Assert.Single(
                new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([
                    new CellsGrouping(First, [A]),
                    new CellsGrouping(equal, [B]),
                ])
            );

        Assert.Same(First, run.Key);
        Assert.True(run.Value.SequenceEqual([A, B]));
    }

    [Fact]
    public void KeepsGroupingsSeparatedByOtherTableApart()
    {
        KeyValuePair<
            ITable,
            IEnumerable<IEnumerable<KeyValuePair<IColumn, ICell>>>
        >[] runs =
        [
            .. new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([
                new CellsGrouping(First, [A]),
                new CellsGrouping(Second, [B]),
                new CellsGrouping(First, [C]),
            ]),
        ];

        Assert.Equal([First, Second, First], runs.Select(x => x.Key));
        Assert.True(runs[0].Value.SequenceEqual([A]));
        Assert.True(runs[1].Value.SequenceEqual([B]));
        Assert.True(runs[2].Value.SequenceEqual([C]));
    }

    [Fact]
    public void NonGenericEnumerationYieldsEveryRun()
    {
        Assert.Equal(
            2,
            new NonGenericItems(
                new MergedAdjacentGroupings<IEnumerable<KeyValuePair<IColumn, ICell>>>([
                    new CellsGrouping(First, [A]),
                    new CellsGrouping(First, [B]),
                    new CellsGrouping(Second, [C]),
                ])
            ).Count()
        );
    }

    private static IEnumerable<KeyValuePair<IColumn, ICell>> Cells(string value)
    {
        return [new KeyValuePair<IColumn, ICell>(Id, new Cell(new String(value)))];
    }
}
