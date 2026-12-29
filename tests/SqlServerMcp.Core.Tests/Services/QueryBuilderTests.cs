using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

/// <summary>
/// The whole SQL text is compared, on purpose: these tests are also the documentation of the queries the server can write.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryBuilderTests
{
    private static readonly ColumnRow _productId = Column("ProductID", "int");
    private static readonly ColumnRow _name = Column("Name", "nvarchar");
    private static readonly ColumnRow _color = Column("Color", "nvarchar");
    private static readonly ColumnRow _listPrice = Column("ListPrice", "money");

    // SELECT [Name], [ListPrice] with the default order: each test changes only what it is about.
    private static readonly ValidatedQuery _query = new(
        TableName.Parse("SalesLT.Product"),
        Columns: [_name, _listPrice],
        Filters: [],
        OrderBy: [],
        PrimaryKeyColumns: ["ProductID"],
        Top: 20);

    [Fact]
    public void Build_OnlyColumns_ReadsOneMoreRowInPrimaryKeyOrder()
    {
        var query = QueryBuilder.Build(_query);

        AssertSql("""
            SELECT TOP (@p0) [Name], [ListPrice]
            FROM [SalesLT].[Product]
            ORDER BY [ProductID] ASC;
            """, query);
        Assert.Equal([new SqlQueryParameter("@p0", 21, "int")], query.Parameters);
    }

    [Fact]
    public void Build_Groups_AreAndInsideAndOrBetween()
    {
        var query = QueryBuilder.Build(_query with
        {
            Filters =
            [
                [new(_color, FilterOperator.Equal, ["Black"]), new(_listPrice, FilterOperator.LessThan, [30m])],
                [new(_name, FilterOperator.Like, ["Road%"])]
            ]
        });

        AssertSql("""
            SELECT TOP (@p0) [Name], [ListPrice]
            FROM [SalesLT].[Product]
            WHERE ([Color] = @p1 AND [ListPrice] < @p2) OR ([Name] LIKE @p3)
            ORDER BY [ProductID] ASC;
            """, query);
        Assert.Equal(
            [
                new SqlQueryParameter("@p0", 21, "int"),
                new SqlQueryParameter("@p1", "Black", "nvarchar"),
                new SqlQueryParameter("@p2", 30m, "money"),
                new SqlQueryParameter("@p3", "Road%", "nvarchar")
            ],
            query.Parameters);
    }

    [Fact]
    public void Build_InAndIsNull_WriteListAndNoParameter()
    {
        var query = QueryBuilder.Build(_query with
        {
            Filters = [[new(_productId, FilterOperator.In, [680, 706]), new(_color, FilterOperator.IsNull, [])]]
        });

        AssertSql("""
            SELECT TOP (@p0) [Name], [ListPrice]
            FROM [SalesLT].[Product]
            WHERE ([ProductID] IN (@p1, @p2) AND [Color] IS NULL)
            ORDER BY [ProductID] ASC;
            """, query);
        Assert.Equal([21, 680, 706], query.Parameters.Select(parameter => parameter.Value));
    }

    [Fact]
    public void Build_RequestedOrder_IsFollowedByMissingPrimaryKeyColumns()
    {
        // Composite key, with one of its columns already in the requested order: it must not be repeated.
        var query = QueryBuilder.Build(_query with
        {
            OrderBy = [new(_listPrice, SortDirection.Desc), new(_productId, SortDirection.Desc)],
            PrimaryKeyColumns = ["ProductID", "Name"]
        });

        AssertSql("""
            SELECT TOP (@p0) [Name], [ListPrice]
            FROM [SalesLT].[Product]
            ORDER BY [ListPrice] DESC, [ProductID] DESC, [Name] ASC;
            """, query);
    }

    [Fact]
    public void Build_NoOrderAndNoPrimaryKey_HasNoOrderBy()
    {
        var query = QueryBuilder.Build(_query with { PrimaryKeyColumns = [] });

        AssertSql("""
            SELECT TOP (@p0) [Name], [ListPrice]
            FROM [SalesLT].[Product];
            """, query);
    }

    [Fact]
    public void Build_MaliciousValue_IsOnlyInParameters()
    {
        const string malicious = "x'; DROP TABLE SalesLT.Product; --";

        var query = QueryBuilder.Build(_query with { Filters = [[new(_name, FilterOperator.Equal, [malicious])]] });

        Assert.DoesNotContain("DROP", query.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(malicious, query.Parameters[1].Value);
    }

    [Fact]
    public void Build_ColumnNameWithBracket_IsEscapedEverywhere()
    {
        // The name comes from the database, not from the agent, but a column can really be called like this.
        var strange = Column("a] FROM x; --", "int");

        var query = QueryBuilder.Build(_query with
        {
            Columns = [strange],
            Filters = [[new(strange, FilterOperator.IsNull, [])]],
            OrderBy = [new(strange, SortDirection.Asc)],
            PrimaryKeyColumns = [strange.Name]
        });

        AssertSql("""
            SELECT TOP (@p0) [a]] FROM x; --]
            FROM [SalesLT].[Product]
            WHERE ([a]] FROM x; --] IS NULL)
            ORDER BY [a]] FROM x; --] ASC;
            """, query);
    }

    private static void AssertSql(string expected, SqlQuery query)
    {
        // The line breaks of this source file depend on the Git settings of the machine.
        Assert.Equal(expected.ReplaceLineEndings("\n"), query.Text);
    }

    private static ColumnRow Column(string name, string typeName)
    {
        return new ColumnRow(1, name, typeName, 100, 0, 0, IsNullable: true, Description: null);
    }
}
