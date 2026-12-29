using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryRequestValidatorFiltersTests
{
    private static readonly ColumnRow[] _tableColumns =
    [
        new(1, "Name", "nvarchar", 100, 0, 0, IsNullable: false, Description: null),
        new(2, "Color", "nvarchar", 30, 0, 0, IsNullable: true, Description: null)
    ];

    // IsNull takes no value, so it is a complete condition on its own.
    private static readonly QueryFilter _validFilter = new("Color", FilterOperator.IsNull);

    [Fact]
    public void ValidateFilters_NullList_ReturnsNoFilters()
    {
        var (filters, errors) = Validate(filters: null);

        Assert.Empty(errors);
        Assert.Empty(filters);
    }

    [Fact]
    public void ValidateFilters_ValidFilters_KeepsGroupsAndDatabaseSpelling()
    {
        var (filters, errors) = Validate([new("color", FilterOperator.IsNull), new("NAME", FilterOperator.IsNotNull)], [_validFilter]);

        Assert.Empty(errors);
        Assert.Equal(2, filters.Count);
        Assert.Equal(["Color", "Name"], filters[0].Select(filter => filter.Column.Name));
        Assert.Equal([FilterOperator.IsNull, FilterOperator.IsNotNull], filters[0].Select(filter => filter.Operator));
        Assert.Equal(["Color"], filters[1].Select(filter => filter.Column.Name));
    }

    [Fact]
    public void ValidateFilters_TooManyConditionsAcrossGroups_ReturnsOnlyTooManyConditions()
    {
        // No group is over the limit on its own: the limit counts all the groups together.
        var group = Enumerable.Repeat<QueryFilter?>(new("NotAColumn", FilterOperator.IsNull), QueryRequestValidator.MaxConditions).ToArray();

        var (_, errors) = Validate(group, [_validFilter]);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.TooManyConditions, "filters")], errors);
    }

    [Fact]
    public void ValidateFilters_TooManyEmptyGroups_ReturnsOnlyTooManyConditions()
    {
        // Empty groups have no conditions to count, but a huge list of them must not be checked one by one.
        var groups = Enumerable.Repeat<QueryFilter?[]?>([], QueryRequestValidator.MaxConditions + 1).ToArray();

        var (_, errors) = Validate(groups);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.TooManyConditions, "filters")], errors);
    }

    [Fact]
    public void ValidateFilters_ExactlyMaxConditions_ReturnsNoErrors()
    {
        var group = Enumerable.Repeat<QueryFilter?>(_validFilter, QueryRequestValidator.MaxConditions).ToArray();

        var (_, errors) = Validate([group]);

        Assert.Empty(errors);
    }

    [Fact]
    public void ValidateFilters_NullOrEmptyGroup_ReturnsEmptyFilterGroup()
    {
        var (_, errors) = Validate([_validFilter], null, []);

        Assert.Equal(
            [
                new QueryValidationError(QueryValidationErrorCode.EmptyFilterGroup, "filters[1]"),
                new QueryValidationError(QueryValidationErrorCode.EmptyFilterGroup, "filters[2]")
            ],
            errors);
    }

    [Fact]
    public void ValidateFilters_NullCondition_ReturnsMissingCondition()
    {
        var (_, errors) = Validate([_validFilter, null]);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.MissingCondition, "filters[0][1]")], errors);
    }

    [Theory]
    [InlineData(null, QueryValidationErrorCode.InvalidColumnName)]
    [InlineData("Color; --", QueryValidationErrorCode.InvalidColumnName)]
    [InlineData("Price", QueryValidationErrorCode.ColumnNotFound)]
    public void ValidateFilters_WrongColumn_ReturnsCodeAndPosition(string? column, QueryValidationErrorCode expected)
    {
        var (_, errors) = Validate([_validFilter], [_validFilter, new(column, FilterOperator.IsNull)]);

        Assert.Equal([new QueryValidationError(expected, "filters[1][1].column")], errors);
    }

    [Theory]
    [InlineData(null)]
    // The SDK accepts a number as an operator, even one that is not in the enum.
    [InlineData((FilterOperator)42)]
    public void ValidateFilters_MissingOrUndefinedOperator_ReturnsInvalidOperator(FilterOperator? filterOperator)
    {
        var (_, errors) = Validate([new QueryFilter("Color", filterOperator)]);

        Assert.Equal([new QueryValidationError(QueryValidationErrorCode.InvalidOperator, "filters[0][0].operator")], errors);
    }

    [Fact]
    public void ValidateFilters_WrongColumnAndOperator_ReturnsBothErrors()
    {
        var (_, errors) = Validate([new QueryFilter("Price", Operator: null)]);

        Assert.Equal(
            [
                new QueryValidationError(QueryValidationErrorCode.ColumnNotFound, "filters[0][0].column"),
                new QueryValidationError(QueryValidationErrorCode.InvalidOperator, "filters[0][0].operator")
            ],
            errors);
    }

    private static (IReadOnlyList<IReadOnlyList<ValidatedFilter>> Filters, List<QueryValidationError> Errors) Validate(params QueryFilter?[]?[]? filters)
    {
        var request = new QueryTableRequest("SalesLT.Product", Columns: ["Name"], filters, OrderBy: null, Top: null);
        var errors = new List<QueryValidationError>();

        var validFilters = QueryRequestValidator.ValidateFilters(request, _tableColumns, errors);

        return (validFilters, errors);
    }
}