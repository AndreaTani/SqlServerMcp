using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class FilterOperatorSqlTests
{
    /// <summary>
    /// Every value of <see cref="FilterOperator"/>, read at run time: a value added later is tested automatically.
    /// </summary>
    public static TheoryData<FilterOperator> AllOperators => [.. Enum.GetValues<FilterOperator>()];

    [Theory]
    [InlineData(FilterOperator.Equal, "=")]
    [InlineData(FilterOperator.NotEqual, "<>")]
    [InlineData(FilterOperator.LessThan, "<")]
    [InlineData(FilterOperator.LessThanOrEqual, "<=")]
    [InlineData(FilterOperator.GreaterThan, ">")]
    [InlineData(FilterOperator.GreaterThanOrEqual, ">=")]
    [InlineData(FilterOperator.Like, "LIKE")]
    [InlineData(FilterOperator.In, "IN")]
    [InlineData(FilterOperator.IsNull, "IS NULL")]
    [InlineData(FilterOperator.IsNotNull, "IS NOT NULL")]
    public void ToSql_ReturnsSqlOperator(FilterOperator filterOperator, string sqlText)
    {
        // Arrange
        // Act
        var textResult = FilterOperatorSql.ToSql(filterOperator);

        // Assert
        Assert.Equal(sqlText, textResult);
    }

    [Theory]
    [MemberData(nameof(AllOperators))]
    public void ToSql_EveryOperator_ReturnsText(FilterOperator filterOperator)
    {
        // Arrange
        // Act
        // ToSql has a discard arm, so the compiler does not report a missing value:
        // this test is what fails when a FilterOperator value has no SQL text.
        var textResult = FilterOperatorSql.ToSql(filterOperator);

        // Assert
        Assert.NotEmpty(textResult);
    }

    [Fact]
    public void ToSql_UndefinedOperator_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var filterOperator = (FilterOperator)(-1);

        // Act
        // Assert
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => FilterOperatorSql.ToSql(filterOperator));
        Assert.Equal(filterOperator, exception.ActualValue);
    }
}
