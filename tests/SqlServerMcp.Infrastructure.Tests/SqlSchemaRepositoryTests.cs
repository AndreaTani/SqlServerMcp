using Microsoft.Extensions.Options;

using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Infrastructure.Tests.Support;

namespace SqlServerMcp.Infrastructure.Tests;

/// <summary>
/// Runs the repository queries against the AdventureWorksLT test database as mcp_reader, so the results
/// include what the login cannot see: SalesLT.Customer and SalesLT.Address are invisible, and so are alias types such as dbo.Name.
/// The expected values come from the sample database and from manual checks in SSMS.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Database)]
public sealed class SqlSchemaRepositoryTests
{
    private readonly SqlSchemaRepository _repository = new(
        new SqlConnectionFactory(TestDatabase.ConnectionString()!),
        Options.Create(new SqlMcpOptions()));

    // Customer exists, but mcp_reader has no permissions on it: @ObjectId is NULL and no columns come back.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_InvisibleTable_ReturnsNull()
    {
        var table = TableName.Parse("SalesLT.Customer");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.Null(rows);
    }

    // "manfacturing" is a typo in the sample database itself: the description is returned as stored.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_Product_ReturnsTableDescription()
    {
        var table = TableName.Parse("SalesLT.Product");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        Assert.Equal("Products sold or used in the manfacturing of sold products.", rows.Description);
    }

    // No join may drop a column: with an inner join on the declared type, the Name column (alias type) would disappear.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_Product_ReturnsAllColumns()
    {
        var table = TableName.Parse("SalesLT.Product");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        Assert.Equal(17, rows.Columns.Count);
    }

    // Name is declared as dbo.Name, invisible to mcp_reader: the system type comes from st, in bytes (NVARCHAR(50) = 100).
    [DatabaseFact]
    public async Task GetTableSchemaAsync_AliasTypeColumn_ReturnsSystemType()
    {
        var table = TableName.Parse("SalesLT.Product");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        var column = Assert.Single(rows.Columns, c => c.Name == "Name");
        Assert.Equal("nvarchar", column.TypeName);
        Assert.Equal<short>(100, column.MaxLength);
    }

    // Rows come in no particular order: the test sorts them by KeyOrdinal before comparing.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_CompositePrimaryKey_ReturnsAllKeyColumns()
    {
        var table = TableName.Parse("SalesLT.SalesOrderDetail");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        Assert.Equal([new("SalesOrderID", 1), new("SalesOrderDetailID", 2)], rows.PrimaryKeyColumns.OrderBy(k => k.KeyOrdinal).ToList());
    }

    // Joining on constraint_column_id instead of parent_column_id would return ProductID, column 1 of Product, as the source column.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_ForeignKey_ReturnsColumnPair()
    {
        var table = TableName.Parse("SalesLT.Product");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        var fk = Assert.Single(rows.ForeignKeyColumns, r => r.ConstraintName == "FK_Product_ProductCategory_ProductCategoryID");
        Assert.Equal(1, fk.ConstraintColumnId);
        Assert.Equal("ProductCategoryID", fk.SourceColumn);
        Assert.Equal("SalesLT", fk.ReferencedSchema);
        Assert.Equal("ProductCategory", fk.ReferencedTable);
        Assert.Equal("ProductCategoryID", fk.ReferencedColumn);
    }

    // All three foreign keys of SalesOrderHeader point to Customer or Address, which mcp_reader cannot see.
    [DatabaseFact]
    public async Task GetTableSchemaAsync_ForeignKeysToInvisibleTables_AreOmitted()
    {
        var table = TableName.Parse("SalesLT.SalesOrderHeader");

        var rows = await _repository.GetTableSchemaAsync(table, CancellationToken.None);

        Assert.NotNull(rows);
        Assert.Empty(rows.ForeignKeyColumns);
    }
}
