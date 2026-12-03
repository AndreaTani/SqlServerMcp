using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Tests.Security;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class TableAllowListTests
{
    private readonly TableAllowList _allowList = new(["SalesLT.Product", "SalesLT.SalesOrderHeader"]);

    [Theory]
    [InlineData("SalesLT", "Product")]
    [InlineData("saleslt", "PRODUCT")]
    public void IsAllowed_ListedTable_ReturnsTrue(string schema, string name)
    {
        Assert.True(_allowList.IsAllowed(schema, name));
    }

    [Theory]
    [InlineData("SalesLT", "Customer")]
    [InlineData("dbo", "Product")]
    [InlineData("SalesLT", "Product; DROP TABLE x")]
    public void IsAllowed_UnlistedOrInvalidTable_ReturnsFalse(string schema, string name)
    {
        Assert.False(_allowList.IsAllowed(schema, name));
    }

    [Theory]
    [InlineData("SalesLT.Product", true)]
    [InlineData("dbo.CustomerDetails", false)]
    public void IsAllowed_TableName_ReturnsExpected(string input, bool expected)
    {
        var tableName = TableName.Parse(input);

        var result = _allowList.IsAllowed(tableName);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Constructor_RemovesDuplicatesIgnoringCase()
    {
        var allowList = new TableAllowList(["SalesLT.Product", "saleslt.product"]);

        Assert.Single(allowList.Tables);
    }

    [Fact]
    public void Constructor_InvalidEntry_Throws()
    {
        // A typo or injection attempt in configuration must stop the server, not be skipped silently.
        Assert.Throws<ArgumentException>(() => new TableAllowList(["SalesLT.Product", "bad name"]));
    }

    [Fact]
    public void Constructor_Null_ThrowsArgumentNullException()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => new TableAllowList(null!));

        Assert.Equal("tableNames", exception.ParamName);
    }

    [Fact]
    public void TryGetAllowed_ListedTableWithDifferentCase_ReturnsNameFromAllowList()
    {
        var allowList = new TableAllowList(["SalesLT.Product"]);

        var success = allowList.TryGetAllowed(TableName.Parse("saleslt.PRODUCT"), out var tableName);

        Assert.True(success);
        Assert.Equal("SalesLT", tableName.Schema, StringComparer.Ordinal);
        Assert.Equal("Product", tableName.Name, StringComparer.Ordinal);
    }
}
