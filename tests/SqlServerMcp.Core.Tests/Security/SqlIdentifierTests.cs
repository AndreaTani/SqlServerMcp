using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Tests.Security;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class SqlIdentifierTests
{
    [Theory]
    [InlineData("ProductID")]
    [InlineData("_rowguid")]
    [InlineData("Address2")]
    public void IsValid_ValidIdentifier_ReturnsTrue(string? identifierName)
    {
        // Arrange
        // Act
        var isValid = SqlIdentifier.IsValid(identifierName);

        // Assert
        Assert.True(isValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" Name")]
    [InlineData("Name\n")]
    [InlineData("SalesLT.Product")]
    [InlineData("Name]; DROP TABLE x; --")]
    public void IsValid_InvalidIdentifier_ReturnsFalse(string? identifierName)
    {
        // Arrange
        // Act
        var isValid = SqlIdentifier.IsValid(identifierName);

        // Assert
        Assert.False(isValid);
    }

    [Theory]
    [InlineData("Name", "[Name]")]
    [InlineData("a]b", "[a]]b]")]
    public void Quote_ReturnsBracketedIdentifier(string identifierName, string identifierNameQuoted)
    {
        // Arrange
        // Act
        var quoted = SqlIdentifier.Quote(identifierName);

        // Assert
        Assert.Equal(identifierNameQuoted, quoted);
    }
}
