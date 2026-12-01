using Moq;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class SchemaServiceTests
{
    private readonly Mock<ISchemaRepository> _repository = new(MockBehavior.Strict);

    #region ListTablesAsync

    [Fact]
    public async Task ListTablesAsync_FiltersOutTablesNotInAllowList()
    {
        // The database login can see more than it should (e.g. someone granted too much).
        IReadOnlyList<TableInfo> visibleToLogin =
        [
            new TableInfo("SalesLT", "Product", "Products sold"),
            new TableInfo("SalesLT", "Customer", "Contains password hashes"),
            new TableInfo("dbo", "BuildVersion", null),
        ];
        _repository
            .Setup(r => r.GetTablesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(visibleToLogin);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.ListTablesAsync(CancellationToken.None);

        var table = Assert.Single(result);
        Assert.Equal("Product", table.Name);
    }

    [Fact]
    public async Task ListTablesAsync_SortsBySchemaThenName()
    {
        IReadOnlyList<TableInfo> unsorted =
        [
            new TableInfo("SalesLT", "SalesOrderHeader", null),
            new TableInfo("SalesLT", "Product", null),
        ];
        _repository
            .Setup(r => r.GetTablesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(unsorted);

        var service = new SchemaService(
            _repository.Object,
            new TableAllowList(["SalesLT.SalesOrderHeader", "SalesLT.Product"]));

        var result = await service.ListTablesAsync(CancellationToken.None);

        Assert.Collection(
            result,
            t => Assert.Equal("Product", t.Name),
            t => Assert.Equal("SalesOrderHeader", t.Name));
    }

    [Fact]
    public async Task ListTablesAsync_PassesCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();
        _repository
            .Setup(r => r.GetTablesAsync(cts.Token))
            .ReturnsAsync(Array.Empty<TableInfo>());

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        await service.ListTablesAsync(cts.Token);

        _repository.Verify(r => r.GetTablesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task ListTablesAsync_IgnoresMalformedNamesFromDatabase()
    {
        // The database returns malformed names; SchemaService must drop them instead of throwing.
        IReadOnlyList<TableInfo> visibleToLogin =
        [
            new TableInfo("SalesLT", "Product", "Products sold"),
            new TableInfo("Sales.LT", "Product", null),
            new TableInfo("SalesLT", "Product; DROP TABLE x", null),
        ];
        _repository
            .Setup(r => r.GetTablesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(visibleToLogin);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.ListTablesAsync(CancellationToken.None);

        var table = Assert.Single(result);
        Assert.Equal("SalesLT", table.Schema);
        Assert.Equal("Product", table.Name);
    }

    [Fact]
    public async Task ListTablesAsync_RepositoryFails_PropagatesException()
    {
        var failureException = new InvalidOperationException("Database doesn't respond");
        _repository
            .Setup(r => r.GetTablesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(failureException);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListTablesAsync(CancellationToken.None));

        Assert.Same(failureException, exception);
    }

    #endregion

    #region DescribeTableAsync

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1Table")]
    [InlineData(".Product")]
    [InlineData("SalesLT.Product; DROP TABLE x")]
    public async Task DescribeTableAsync_InvalidName_ReturnsInvalidNameWithoutCallingRepository(string? input)
    {
        var repository = new Mock<ISchemaRepository>(MockBehavior.Strict);
        var service = new SchemaService(repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync(input, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.InvalidName, result.Error);
        Assert.Null(result.Value);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DescribeTableAsync_NotAllowedName_ReturnsNotAllowedWithoutCallingRepository()
    {
        var repository = new Mock<ISchemaRepository>(MockBehavior.Strict);
        var service = new SchemaService(repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("SalesLT.Customer", CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.NotAllowed, result.Error);
        Assert.Null(result.Value);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DescribeTableAsync_TableNotFound_ReturnsNotFound()
    {
        var repository = new Mock<ISchemaRepository>(MockBehavior.Strict);
        repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TableSchemaRows?)null);

        var service = new SchemaService(repository.Object, new TableAllowList(["SalesLT.Product"]));
        
        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.NotFound, result.Error);
        Assert.Null(result.Value);
        repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_TableWithOneColumn_ReturnsDetails()
    {
        var rows = new TableSchemaRows(
            Description: "Products sold",
            Columns: [new ColumnRow(1, "ProductID", "int", 4, 10, 0, false, "Primary key")],
            PrimaryKeyColumns: [],
            ForeignKeyColumns: []);

        var repository = new Mock<ISchemaRepository>(MockBehavior.Strict);
        repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SalesLT", result.Value.Schema);
        Assert.Equal("Product", result.Value.Name);
        Assert.Equal("Products sold", result.Value.Description);
        Assert.Empty(result.Value.PrimaryKey);
        Assert.Empty(result.Value.ForeignKeys);
        Assert.Equal(new ColumnInfo("ProductID", "int", false, "Primary key"), Assert.Single(result.Value.Columns));
        repository.VerifyAll();
    }

    #endregion
}
