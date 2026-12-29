using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryRequestValidatorOrderAndTopTests
{
    private const int MaxRows = 100;

    private static readonly ColumnRow[] _tableColumns =
    [
        new(1, "Name", "nvarchar", 100, 0, 0, IsNullable: false, Description: null),
        new(2, "ListPrice", "money", 8, 19, 4, IsNullable: false, Description: null),
        new(3, "ThumbNailPhoto", "varbinary", -1, 0, 0, IsNullable: true, Description: null)
    ];

    [Fact]
    public void ValidateOrderBy_NullList_ReturnsNoOrder()
    {
        var (order, errors) = ValidateOrderBy(orderBy: null);

        Assert.Empty(errors);
        Assert.Empty(order);
    }

    [Fact]
    public void ValidateOrderBy_ValidOrder_KeepsOrderAndDirections()
    {
        // Name is not one of the requested columns: sorting by it is allowed.
        var (order, errors) = ValidateOrderBy(new("listprice", SortDirection.Desc), new("Name"));

        Assert.Empty(errors);
        Assert.Equal([("ListPrice", SortDirection.Desc), ("Name", SortDirection.Asc)], order.Select(item => (item.Column.Name, item.Direction)));
    }

    [Fact]
    public void ValidateOrderBy_TooManyColumns_ReturnsOnlyTooManySortColumns()
    {
        var orderBy = Enumerable.Repeat<QueryOrder?>(new("NotAColumn"), QueryRequestValidator.MaxSortColumns + 1).ToArray();

        var (_, errors) = ValidateOrderBy(orderBy);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.TooManySortColumns, "orderBy")], errors);
    }

    [Theory]
    [InlineData("Price", SortDirection.Asc, QueryValidationErrorCode.ColumnNotFound, "column")]
    [InlineData("Name DESC", SortDirection.Asc, QueryValidationErrorCode.InvalidColumnName, "column")]
    [InlineData("name", SortDirection.Desc, QueryValidationErrorCode.DuplicateColumn, "column")]
    [InlineData("ThumbNailPhoto", SortDirection.Asc, QueryValidationErrorCode.ColumnNotSortable, "column")]
    [InlineData("ListPrice", (SortDirection)42, QueryValidationErrorCode.InvalidDirection, "direction")]
    public void ValidateOrderBy_WrongItem_ReturnsCodeAndPosition(string column, SortDirection direction, QueryValidationErrorCode expected, string position)
    {
        var (_, errors) = ValidateOrderBy(new("Name"), new(column, direction));

        Assert.Equal([new QueryValidationError(expected, $"orderBy[1].{position}")], errors);
    }

    [Fact]
    public void ValidateOrderBy_NullItem_ReturnsMissingSortColumn()
    {
        var (_, errors) = ValidateOrderBy(new("Name"), null);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.MissingSortColumn, "orderBy[1]")], errors);
    }

    [Theory]
    [InlineData(null, MaxRows, QueryRequestValidator.DefaultRows)]
    // The configured maximum wins over the default.
    [InlineData(null, 5, 5)]
    [InlineData(1, MaxRows, 1)]
    [InlineData(MaxRows, MaxRows, MaxRows)]
    public void ValidateTop_ValidTop_ReturnsRows(int? top, int maxRows, int expected)
    {
        var errors = new List<QueryValidationError>();

        Assert.Equal(expected, QueryRequestValidator.ValidateTop(Request(orderBy: null, top), maxRows, errors));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(MaxRows + 1)]
    public void ValidateTop_OutOfRange_ReturnsTopOutOfRange(int top)
    {
        var errors = new List<QueryValidationError>();

        QueryRequestValidator.ValidateTop(Request(orderBy: null, top), MaxRows, errors);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.TopOutOfRange, "top")], errors);
    }

    private static (IReadOnlyList<ValidatedOrder> Order, List<QueryValidationError> Errors) ValidateOrderBy(params QueryOrder?[]? orderBy)
    {
        var errors = new List<QueryValidationError>();

        return (QueryRequestValidator.ValidateOrderBy(Request(orderBy, top: null), _tableColumns, errors), errors);
    }

    private static QueryTableRequest Request(QueryOrder?[]? orderBy, int? top)
    {
        return new QueryTableRequest("SalesLT.Product", Columns: ["ListPrice"], Filters: null, orderBy, top);
    }
}
