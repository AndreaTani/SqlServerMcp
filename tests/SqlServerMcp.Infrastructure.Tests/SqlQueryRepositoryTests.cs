using System.Text.Json;

using Microsoft.Extensions.Options;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;
using SqlServerMcp.Infrastructure.Tests.Support;

namespace SqlServerMcp.Infrastructure.Tests;

/// <summary>
/// Runs query_table requests against the AdventureWorksLT test database as mcp_reader, from the request to the rows:
/// the SQL written by Core must be accepted by a real SQL Server, and mean what the request says.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Database)]
public sealed class SqlQueryRepositoryTests
{
    private const string Product = "SalesLT.Product";

    private static readonly string[] _colors = ["Black", "White"];

    private readonly QueryService _service;

    public SqlQueryRepositoryTests()
    {
        var options = Options.Create(new SqlMcpOptions());
        var connectionFactory = new SqlConnectionFactory(TestDatabase.ConnectionString()!);

        _service = new QueryService(
            new SqlSchemaRepository(connectionFactory, options),
            new SqlQueryRepository(connectionFactory, options),
            new TableAllowList([Product, "SalesLT.SalesOrderHeader", "SalesLT.SalesOrderDetail"]),
            options.Value);
    }

    [DatabaseFact]
    public async Task QueryTable_ByPrimaryKey_ReturnsTheRow()
    {
        var result = await QueryAsync(new(Product, ["ProductID", "Name", "ListPrice"], [[Filter("ProductID", FilterOperator.Equal, 680)]], OrderBy: null, Top: null));

        Assert.Equal([[680, "HL Road Frame - Black, 58", 1431.50m]], result.Rows);
        Assert.False(result.Truncated);
    }

    [DatabaseFact]
    public async Task QueryTable_TwoGroups_ReturnsRowsMatchingAtLeastOne()
    {
        var result = await QueryAsync(new(
            Product,
            ["Name", "Color", "ListPrice"],
            [
                [Filter("Color", FilterOperator.In, _colors), Filter("ListPrice", FilterOperator.LessThan, 30)],
                [Filter("Name", FilterOperator.Like, "Road-150%")]
            ],
            OrderBy: null,
            Top: 100));

        var cheap = result.Rows.Count(row => row[1] is "Black" or "White" && (decimal)row[2]! < 30);
        var road = result.Rows.Count(row => ((string)row[0]!).StartsWith("Road-150", StringComparison.Ordinal));

        // Both groups contribute, and no row comes from anywhere else.
        Assert.True(cheap > 0);
        Assert.True(road > 0);
        Assert.Equal(result.Rows.Count, cheap + road);
    }

    [DatabaseFact]
    public async Task QueryTable_IsNull_ReturnsNullValues()
    {
        var result = await QueryAsync(new(Product, ["SellEndDate"], [[new("SellEndDate", FilterOperator.IsNull)]], OrderBy: null, Top: 5));

        Assert.NotEmpty(result.Rows);
        Assert.All(result.Rows, row => Assert.Null(row[0]));
    }

    [DatabaseFact]
    public async Task QueryTable_MoreRowsThanTop_ReturnsTopRowsInOrderAndTruncated()
    {
        var result = await QueryAsync(new(Product, ["ListPrice", "ProductID"], Filters: null, [new("ListPrice", SortDirection.Desc)], Top: 10));

        Assert.Equal(10, result.Rows.Count);
        Assert.True(result.Truncated);

        // Several products have the same price: inside a price the primary key decides.
        var expected = result.Rows.OrderByDescending(row => (decimal)row[0]!).ThenBy(row => (int)row[1]!);
        Assert.Equal(expected, result.Rows);
    }

    [DatabaseFact]
    public async Task QueryTable_BinaryColumn_IsOmittedButCanBeCheckedForNull()
    {
        var result = await QueryAsync(new(Product, ["ProductID", "ThumbNailPhoto"], [[new("ThumbNailPhoto", FilterOperator.IsNotNull)]], OrderBy: null, Top: 1));

        Assert.Single(result.Rows);
        Assert.Equal(["ProductID"], result.Columns);
        Assert.Equal(["ThumbNailPhoto"], result.OmittedColumns);
    }

    [DatabaseFact]
    public async Task QueryTable_SqlInValue_IsComparedAsText()
    {
        // If the value became part of the SQL, the condition would be true for every row.
        var result = await QueryAsync(new(Product, ["Name"], [[Filter("Name", FilterOperator.Equal, "x' OR 1 = 1; --")]], OrderBy: null, Top: null));

        Assert.Empty(result.Rows);
    }

    [DatabaseFact]
    public async Task GetRowsAsync_SlowQuery_ThrowsTimeoutException()
    {
        var repository = new SqlQueryRepository(
            new SqlConnectionFactory(TestDatabase.ConnectionString()!),
            Options.Create(new SqlMcpOptions { CommandTimeoutSeconds = 1 }));

        // Core never writes a query like this one: it is only a safe way to be slow.
        var query = new SqlQuery("WAITFOR DELAY '00:00:05'; SELECT 1 AS [Value];", []);

        await Assert.ThrowsAsync<TimeoutException>(() => repository.GetRowsAsync(query, CancellationToken.None));
    }

    // The next three tests read a row, then look for it with its own values: every type must survive the way out as JSON and the way back as a parameter.

    [DatabaseFact]
    public async Task QueryTable_ProductValues_FindTheirOwnRow()
    {
        await AssertRowIsFoundByItsValuesAsync(Product, "ProductID", "Name", "ListPrice", "Weight", "SellStartDate", "rowguid");
    }

    [DatabaseFact]
    public async Task QueryTable_OrderHeaderValues_FindTheirOwnRow()
    {
        await AssertRowIsFoundByItsValuesAsync("SalesLT.SalesOrderHeader", "Status", "OnlineOrderFlag", "OrderDate", "SalesOrderNumber", "TotalDue");
    }

    [DatabaseFact]
    public async Task QueryTable_OrderDetailValues_FindTheirOwnRow()
    {
        await AssertRowIsFoundByItsValuesAsync("SalesLT.SalesOrderDetail", "SalesOrderDetailID", "OrderQty", "UnitPrice", "LineTotal");
    }

    private async Task AssertRowIsFoundByItsValuesAsync(string table, params string[] columns)
    {
        var first = await QueryAsync(new(table, columns, Filters: null, OrderBy: null, Top: 1));
        var row = Assert.Single(first.Rows);

        var filters = columns.Select((column, index) => Filter(column, FilterOperator.Equal, row[index]!)).ToList();
        var found = await QueryAsync(new(table, columns, [filters], OrderBy: null, Top: null));

        Assert.Contains(row, found.Rows);
    }

    private async Task<QueryTableResult> QueryAsync(QueryTableRequest request)
    {
        var result = await _service.QueryTableAsync(request, CancellationToken.None);

        // On failure the message shows what was refused, instead of a NullReferenceException.
        var error = result.Error;
        Assert.True(result.IsSuccess, $"{error?.TableError} {string.Join(", ", error?.ValidationErrors ?? [])}");

        return result.Value;
    }

    private static QueryFilter Filter(string column, FilterOperator filterOperator, object value)
    {
        return new QueryFilter(column, filterOperator, JsonSerializer.SerializeToElement(value));
    }
}
