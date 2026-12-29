using Moq;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

/// <summary>
/// The steps of a request and their order. The single rules are in the tests of the validator and of the builder.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryServiceTests
{
    private static readonly TableName _product = TableName.Parse("SalesLT.Product");

    private static readonly TableSchemaRows _schema = new(
        Description: null,
        Columns:
        [
            new(1, "ProductID", "int", 4, 10, 0, IsNullable: false, Description: null),
            new(2, "Name", "nvarchar", 100, 0, 0, IsNullable: false, Description: null),
            new(3, "ThumbNailPhoto", "varbinary", -1, 0, 0, IsNullable: true, Description: null)
        ],
        // Not in key order: the service must sort them.
        PrimaryKeyColumns: [new("Name", 2), new("ProductID", 1)],
        ForeignKeyColumns: []);

    private static readonly QueryTableRequest _request = new("SalesLT.Product", Columns: ["name"], Filters: null, OrderBy: null, Top: 2);

    // Strict: a call that the test does not expect, such as a query after a validation error, fails the test.
    private readonly Mock<ISchemaRepository> _schemaRepository = new(MockBehavior.Strict);
    private readonly Mock<IQueryRepository> _queryRepository = new(MockBehavior.Strict);
    private readonly QueryService _service;

    public QueryServiceTests()
    {
        _service = new QueryService(
            _schemaRepository.Object,
            _queryRepository.Object,
            new TableAllowList(["SalesLT.Product"]),
            new SqlMcpOptions { MaxRows = 5 });
    }

    [Theory]
    [InlineData(null, TableLookupError.InvalidName)]
    [InlineData("SalesLT.Product; DROP TABLE x", TableLookupError.InvalidName)]
    [InlineData("SalesLT.Customer", TableLookupError.NotAllowed)]
    public async Task QueryTableAsync_WrongTable_ReturnsTableErrorWithoutCallingRepositories(string? tableName, TableLookupError expected)
    {
        var result = await _service.QueryTableAsync(_request with { TableName = tableName }, CancellationToken.None);

        Assert.Equal(QueryTableError.ForTable(expected), result.Error);
        _schemaRepository.VerifyNoOtherCalls();
        _queryRepository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task QueryTableAsync_TableNotInDatabase_ReturnsNotFound()
    {
        SetupSchema(schema: null);

        var result = await _service.QueryTableAsync(_request, CancellationToken.None);

        Assert.Equal(QueryTableError.ForTable(TableLookupError.NotFound), result.Error);
    }

    [Fact]
    public async Task QueryTableAsync_ErrorsInEveryPart_ReturnsAllOfThemWithoutRunningTheQuery()
    {
        SetupSchema(_schema);

        var request = new QueryTableRequest(
            "SalesLT.Product",
            Columns: ["Price"],
            Filters: [[new("Name", Operator: null)]],
            OrderBy: [null],
            // Over MaxRows (5): the maximum comes from the options.
            Top: 6);

        var result = await _service.QueryTableAsync(request, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(result.Error.Value.IsTableError);
        Assert.Equal(["columns[0]", "filters[0][0].operator", "orderBy[0]", "top"], result.Error.Value.ValidationErrors.Select(error => error.Position));
        _queryRepository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task QueryTableAsync_ManyErrors_ReturnsOnlyTheFirstOnes()
    {
        SetupSchema(_schema);
        var columns = Enumerable.Repeat<string?>("Price", QueryService.MaxErrors + 5).ToArray();

        var result = await _service.QueryTableAsync(_request with { Columns = columns }, CancellationToken.None);

        Assert.Equal(QueryService.MaxErrors, result.Error?.ValidationErrors?.Count);
    }

    [Fact]
    public async Task QueryTableAsync_ValidRequest_RunsQueryAndReturnsRows()
    {
        SetupSchema(_schema);
        SetupRows([["Bike"], ["Helmet"]]);

        // Written in a different case: the result uses the spelling of the allow-list and of the database.
        var result = await _service.QueryTableAsync(_request with { TableName = "saleslt.PRODUCT" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SalesLT", result.Value.Schema);
        Assert.Equal("Product", result.Value.Table);
        Assert.Equal(["Name"], result.Value.Columns);
        Assert.Equal([["Bike"], ["Helmet"]], result.Value.Rows);
        Assert.False(result.Value.Truncated);
        Assert.Empty(result.Value.OmittedColumns);
        _queryRepository.Verify(repository => repository.GetRowsAsync(
            It.Is<SqlQuery>(query => query.Text.EndsWith("ORDER BY [ProductID] ASC, [Name] ASC;", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QueryTableAsync_OneRowMoreThanTop_ReturnsTopRowsAndTruncated()
    {
        SetupSchema(_schema);
        SetupRows([["Bike"], ["Helmet"], ["Jersey"]]);

        var result = await _service.QueryTableAsync(_request, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Truncated);
        Assert.Equal([["Bike"], ["Helmet"]], result.Value.Rows);
    }

    [Fact]
    public async Task QueryTableAsync_BinaryColumn_IsOmittedFromQueryAndReported()
    {
        SetupSchema(_schema);
        SetupRows([]);

        var result = await _service.QueryTableAsync(_request with { Columns = ["ThumbNailPhoto", "Name"] }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(["Name"], result.Value.Columns);
        Assert.Equal(["ThumbNailPhoto"], result.Value.OmittedColumns);
        _queryRepository.Verify(repository => repository.GetRowsAsync(
            It.Is<SqlQuery>(query => !query.Text.Contains("ThumbNailPhoto", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QueryTableAsync_OnlyBinaryColumns_ReturnsNoReadableColumns()
    {
        SetupSchema(_schema);

        var result = await _service.QueryTableAsync(_request with { Columns = ["ThumbNailPhoto"] }, CancellationToken.None);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.NoReadableColumns, "columns")], result.Error?.ValidationErrors);
    }

    [Fact]
    public async Task QueryTableAsync_PassesCancellationTokenToRepositories()
    {
        using var source = new CancellationTokenSource();
        _schemaRepository.Setup(repository => repository.GetTableSchemaAsync(_product, source.Token)).ReturnsAsync(_schema);
        _queryRepository.Setup(repository => repository.GetRowsAsync(It.IsAny<SqlQuery>(), source.Token)).ReturnsAsync([]);

        await _service.QueryTableAsync(_request, source.Token);

        _schemaRepository.VerifyAll();
        _queryRepository.VerifyAll();
    }

    private void SetupSchema(TableSchemaRows? schema)
    {
        _schemaRepository
            .Setup(repository => repository.GetTableSchemaAsync(_product, It.IsAny<CancellationToken>()))
            .ReturnsAsync(schema);
    }

    private void SetupRows(IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        _queryRepository
            .Setup(repository => repository.GetRowsAsync(It.IsAny<SqlQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);
    }
}
