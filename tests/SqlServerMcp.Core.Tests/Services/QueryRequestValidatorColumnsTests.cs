using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryRequestValidatorColumnsTests
{
    private static readonly ColumnRow[] _tableColumns =
    [
        Column(1, "ProductID"),
        Column(2, "Name"),
        Column(3, "Color")
    ];

    [Fact]
    public void ValidateColumns_ValidColumns_ReturnsThemInRequestedOrder()
    {
        // Requested in a different order than the table's.
        var (columns, errors) = Validate("Color", "ProductID");

        Assert.Empty(errors);
        Assert.Equal(["Color", "ProductID"], columns.Select(column => column.Name));
    }

    [Fact]
    public void ValidateColumns_DifferentCase_ReturnsDatabaseSpelling()
    {
        var (columns, errors) = Validate("productid");

        Assert.Empty(errors);
        Assert.Equal(["ProductID"], columns.Select(column => column.Name));
    }

    [Fact]
    public void ValidateColumns_NamesThatDifferOnlyByCase_PrefersExactMatch()
    {
        // Possible in a database with a case-sensitive collation: both are real, different columns.
        var (columns, errors) = Validate([Column(1, "Id"), Column(2, "ID")], "ID", "Id");

        Assert.Empty(errors);
        Assert.Equal(["ID", "Id"], columns.Select(column => column.Name));
    }

    [Fact]
    public void ValidateColumns_NullList_ReturnsColumnsRequired()
    {
        var (_, errors) = Validate(columns: null);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.ColumnsRequired, "columns")], errors);
    }

    [Fact]
    public void ValidateColumns_EmptyList_ReturnsColumnsRequired()
    {
        var (_, errors) = Validate();

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.ColumnsRequired, "columns")], errors);
    }

    [Fact]
    public void ValidateColumns_MoreThanMaxColumns_ReturnsOnlyTooManyColumns()
    {
        // Every name is also invalid: only the limit is reported, because the names must not be checked one by one.
        var requested = Enumerable.Repeat<string?>("not valid", QueryRequestValidator.MaxColumns + 1).ToArray();

        var (_, errors) = Validate(requested);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.TooManyColumns, "columns")], errors);
    }

    [Fact]
    public void ValidateColumns_ExactlyMaxColumns_ReturnsNoErrors()
    {
        var tableColumns = Enumerable.Range(1, QueryRequestValidator.MaxColumns).Select(id => Column(id, $"Column{id}")).ToArray();

        var (columns, errors) = Validate(tableColumns, [.. tableColumns.Select(column => column.Name)]);

        Assert.Empty(errors);
        Assert.Equal(QueryRequestValidator.MaxColumns, columns.Count);
    }

    [Theory]
    [InlineData(null, QueryValidationErrorCode.InvalidColumnName)]
    [InlineData("Name; DROP TABLE x; --", QueryValidationErrorCode.InvalidColumnName)]
    [InlineData("Price", QueryValidationErrorCode.ColumnNotFound)]
    [InlineData("productID", QueryValidationErrorCode.DuplicateColumn)]
    public void ValidateColumns_WrongColumn_ReturnsCodeAndPosition(string? wrongColumn, QueryValidationErrorCode expected)
    {
        var (_, errors) = Validate("ProductID", wrongColumn);

        Assert.Equal([new QueryValidationError(expected, "columns[1]")], errors);
    }

    [Fact]
    public void ValidateColumns_SeveralWrongColumns_ReturnsAllErrorsInRequestOrder()
    {
        var (_, errors) = Validate("Price", "Name", null);

        Assert.Equal(
            [
                new QueryValidationError(QueryValidationErrorCode.ColumnNotFound, "columns[0]"),
                new QueryValidationError(QueryValidationErrorCode.InvalidColumnName, "columns[2]")
            ],
            errors);
    }

    private static (IReadOnlyList<ColumnRow> Columns, List<QueryValidationError> Errors) Validate(params string?[]? columns)
    {
        return Validate(_tableColumns, columns);
    }

    private static (IReadOnlyList<ColumnRow> Columns, List<QueryValidationError> Errors) Validate(ColumnRow[] tableColumns, params string?[]? columns)
    {
        var request = new QueryTableRequest("SalesLT.Product", columns, Filters: null, OrderBy: null, Top: null);
        var errors = new List<QueryValidationError>();

        var validColumns = QueryRequestValidator.ValidateColumns(request, tableColumns, errors);

        return (validColumns, errors);
    }

    private static ColumnRow Column(int id, string name)
    {
        return new ColumnRow(id, name, "int", 4, 10, 0, IsNullable: false, Description: null);
    }
}