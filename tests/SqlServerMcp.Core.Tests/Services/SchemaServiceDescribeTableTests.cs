using Moq;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class SchemaServiceDescribeTableTests
{
    private readonly Mock<ISchemaRepository> _repository = new(MockBehavior.Strict);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1Table")]
    [InlineData(".Product")]
    [InlineData("SalesLT.Product; DROP TABLE x")]
    public async Task DescribeTableAsync_InvalidName_ReturnsInvalidNameWithoutCallingRepository(string? input)
    {
        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync(input, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.InvalidName, result.Error);
        Assert.Null(result.Value);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DescribeTableAsync_NotAllowedName_ReturnsNotAllowedWithoutCallingRepository()
    {
        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("SalesLT.Customer", CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.NotAllowed, result.Error);
        Assert.Null(result.Value);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DescribeTableAsync_TableNotFound_ReturnsNotFound()
    {
        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TableSchemaRows?)null);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));
        
        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.NotFound, result.Error);
        Assert.Null(result.Value);
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_TableWithOneColumn_ReturnsDetails()
    {
        var rows = new TableSchemaRows(
            Description: "Products sold",
            Columns: [new ColumnRow(1, "ProductID", "int", 4, 10, 0, false, "Primary key")],
            PrimaryKeyColumns: [],
            ForeignKeyColumns: []);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SalesLT", result.Value.Schema);
        Assert.Equal("Product", result.Value.Name);
        Assert.Equal("Products sold", result.Value.Description);
        Assert.Empty(result.Value.PrimaryKey);
        Assert.Empty(result.Value.ForeignKeys);
        Assert.Equal(new ColumnInfo("ProductID", "INT", false, "Primary key"), Assert.Single(result.Value.Columns));
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_ColumnsInAnyOrder_ReturnsColumnsByColumnId()
    {
        var rows = new TableSchemaRows(
            Description: null,
            Columns: [
                new ColumnRow(3, "ListPrice", "money", 8, 19, 4, false, null),
                new ColumnRow(1, "ProductID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "Name", "nvarchar", 100, 0, 0, false, null),
            ],
            PrimaryKeyColumns: [],
            ForeignKeyColumns: []);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SalesLT", result.Value.Schema);
        Assert.Equal("Product", result.Value.Name);
        Assert.Equal(["ProductID", "Name", "ListPrice"], result.Value.Columns.Select(c => c.Name));
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_CompositePrimaryKey_ReturnsColumnsInKeyOrder()
    {
        // Key order differs from column order, and the key rows arrive reversed:
        // in AdventureWorksLT the two orders always match, so a wrong ordering would go unnoticed there.
        var rows = new TableSchemaRows(
            Description: null,
            Columns:
            [
                new ColumnRow(1, "SalesOrderID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "LineNumber", "int", 4, 10, 0, false, null),
            ],
            PrimaryKeyColumns:
            [
                new PrimaryKeyColumnRow("SalesOrderID", 2),
                new PrimaryKeyColumnRow("LineNumber", 1),
            ],
            ForeignKeyColumns: []);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Order"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Order"]));

        var result = await service.DescribeTableAsync("SalesLT.Order", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(["LineNumber", "SalesOrderID"], result.Value.PrimaryKey);
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_CompositeForeignKey_GroupsAndOrdersColumnPairs()
    {
        // The two rows of the composite key arrive in reverse ConstraintColumnId order,
        // so the test fails if the column pairs keep the order the rows arrive in.
        var rows = new TableSchemaRows(
            Description: null,
            Columns:
            [
                new ColumnRow(1, "HeaderID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "HeaderVersion", "int", 4, 10, 0, false, null),
            ],
            PrimaryKeyColumns: [],
            ForeignKeyColumns:
            [
                new ForeignKeyColumnRow("FK_Product_Header", 2, "HeaderVersion", "SalesLT", "Header", "Version"),
                new ForeignKeyColumnRow("FK_Product_Header", 1, "HeaderID", "SalesLT", "Header", "ID"),
            ]);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product", "SalesLT.Header"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        var foreignKey = Assert.Single(result.Value.ForeignKeys);
        Assert.Equal(["HeaderID", "HeaderVersion"], foreignKey.SourceColumns);
        Assert.Equal("SalesLT", foreignKey.ReferencedTableSchema);
        Assert.Equal("Header", foreignKey.ReferencedTableName);
        Assert.Equal(["ID", "Version"], foreignKey.ReferencedColumns);
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_MultipleForeignKeys_OrdersByFirstSourceColumn()
    {
        // The foreign key rows arrive neither in column order nor in constraint name order
        // (alphabetically BillTo, ShipTo, Customer: the opposite of the expected order),
        // so the test fails both without ordering and with ordering by constraint name.
        var rows = new TableSchemaRows(
            Description: null,
            Columns:
            [
                new ColumnRow(1, "CustomerID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "ShipToAddressID", "int", 4, 10, 0, true, null),
                new ColumnRow(3, "BillToAddressID", "int", 4, 10, 0, true, null),
            ],
            PrimaryKeyColumns: [],
            ForeignKeyColumns:
            [
                new ForeignKeyColumnRow("FK_Header_Address_ShipTo", 1, "ShipToAddressID", "SalesLT", "Address", "AddressID"),
                new ForeignKeyColumnRow("FK_Header_Customer", 1, "CustomerID", "SalesLT", "Customer", "CustomerID"),
                new ForeignKeyColumnRow("FK_Header_Address_BillTo", 1, "BillToAddressID", "SalesLT", "Address", "AddressID"),
            ]);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product", "SalesLT.Customer", "SalesLT.Address"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            ["CustomerID", "ShipToAddressID", "BillToAddressID"],
            result.Value.ForeignKeys.Select(fk => fk.SourceColumns[0]));
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_NameWithDifferentCase_UsesNameFromAllowList()
    {
        var rows = new TableSchemaRows(
            Description: null,
            Columns: [new ColumnRow(1, "ProductID", "int", 4, 10, 0, false, null)],
            PrimaryKeyColumns: [],
            ForeignKeyColumns: []);

        // The request uses a different case from the allow-list. The setup expects the configured
        // spelling: the strict mock throws if the service passes the requested name to the repository,
        // which would fail on a case-sensitive collation.
        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        var result = await service.DescribeTableAsync("saleslt.product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SalesLT", result.Value.Schema, StringComparer.Ordinal);
        Assert.Equal("Product", result.Value.Name, StringComparer.Ordinal);
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_ForeignKeysWithSameFirstColumn_OrdersByConstraintName()
    {
        // Both foreign keys start from CustomerID, so ordering by first source column is a tie.
        // The rows arrive in reverse constraint name order: OrderBy is stable,
        // so without a tie-break on the constraint name the input order would survive.
        var rows = new TableSchemaRows(
            Description: null,
            Columns:
            [
                new ColumnRow(1, "CustomerID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "NameOnTheOrder", "nvarchar", 100, 0, 0, true, null),
            ],
            PrimaryKeyColumns: [],
            ForeignKeyColumns:
            [
                new ForeignKeyColumnRow("FK_Header_Customer_Name", 2, "NameOnTheOrder", "SalesLT", "CustomerDetails", "CustomerName"),
                new ForeignKeyColumnRow("FK_Header_Customer_Name", 1, "CustomerID", "SalesLT", "CustomerDetails", "CustomerID"),
                new ForeignKeyColumnRow("FK_Header_Customer", 1, "CustomerID", "SalesLT", "Customer", "CustomerID"),
            ]);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product", "SalesLT.Customer", "SalesLT.CustomerDetails"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            ["Customer", "CustomerDetails"],
            result.Value.ForeignKeys.Select(fk => fk.ReferencedTableName));
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_ForeignKeyToNotAllowedTable_OmitsForeignKeyButKeepsColumn()
    {
        // CustomerDetails is not on the allow-list, so for the agent it does not exist:
        // its foreign key is omitted. NameOnTheOrder is still a column of an allowed table, so it stays.
        var rows = new TableSchemaRows(
            Description: null,
            Columns:
            [
                new ColumnRow(1, "CustomerID", "int", 4, 10, 0, false, null),
                new ColumnRow(2, "NameOnTheOrder", "nvarchar", 100, 0, 0, true, null),
            ],
            PrimaryKeyColumns: [],
            ForeignKeyColumns:
            [
                new ForeignKeyColumnRow("FK_Header_Customer_Name", 1, "NameOnTheOrder", "SalesLT", "CustomerDetails", "CustomerName"),
                new ForeignKeyColumnRow("FK_Header_Customer", 1, "CustomerID", "SalesLT", "Customer", "CustomerID"),
            ]);

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product", "SalesLT.Customer"]));

        var result = await service.DescribeTableAsync("SalesLT.Product", CancellationToken.None);

        Assert.True(result.IsSuccess);
        var foreignKey = Assert.Single(result.Value.ForeignKeys);
        Assert.Equal("Customer", foreignKey.ReferencedTableName);
        Assert.Contains(result.Value.Columns, c => c.Name == "NameOnTheOrder");
        _repository.VerifyAll();
    }

    [Fact]
    public async Task DescribeTableAsync_PassesCancellationTokenToRepository()
    {
        using var cts = new CancellationTokenSource();

        _repository
            .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), cts.Token))
            .ReturnsAsync((TableSchemaRows?)null);

        var service = new SchemaService(_repository.Object, new TableAllowList(["SalesLT.Product"]));

        await service.DescribeTableAsync("SalesLT.Product", cts.Token);

        _repository.VerifyAll();
    }
}
