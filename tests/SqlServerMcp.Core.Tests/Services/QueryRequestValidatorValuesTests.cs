using System.Text.Json;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

/// <summary>
/// The value of a condition, together with its operator and the type of its column.
/// The conversion of each type is in <see cref="FilterValueConverterTests"/>.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public class QueryRequestValidatorValuesTests
{
    private static readonly ColumnRow[] _tableColumns =
    [
        new(1, "ProductID", "int", 4, 10, 0, IsNullable: false, Description: null),
        new(2, "Color", "nvarchar", 30, 0, 0, IsNullable: true, Description: null),
        new(3, "ThumbNailPhoto", "varbinary", -1, 0, 0, IsNullable: true, Description: null),
        new(4, "Comment", "nvarchar", -1, 0, 0, IsNullable: true, Description: null)
    ];

    [Theory]
    [InlineData("ProductID", FilterOperator.GreaterThan, "680")]
    [InlineData("Color", FilterOperator.Like, "\"Bl%\"")]
    [InlineData("Color", FilterOperator.In, "[\"Black\", \"Red\"]")]
    [InlineData("Color", FilterOperator.IsNull, null)]
    [InlineData("ThumbNailPhoto", FilterOperator.IsNotNull, null)]
    public void ValidateFilters_ValidValue_ReturnsNoErrors(string column, FilterOperator filterOperator, string? json)
    {
        var (_, errors) = Validate(column, filterOperator, json);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("Color", FilterOperator.IsNull, "\"Black\"", QueryValidationErrorCode.ValueNotAllowed, "value")]
    [InlineData("Color", FilterOperator.Equal, null, QueryValidationErrorCode.ValueRequired, "value")]
    // An explicit JSON null is the same as no value.
    [InlineData("Color", FilterOperator.Equal, "null", QueryValidationErrorCode.ValueRequired, "value")]
    [InlineData("Color", FilterOperator.In, null, QueryValidationErrorCode.ValueRequired, "value")]
    [InlineData("Color", FilterOperator.In, "\"Black\"", QueryValidationErrorCode.ListRequired, "value")]
    [InlineData("Color", FilterOperator.In, "[]", QueryValidationErrorCode.ListRequired, "value")]
    [InlineData("Color", FilterOperator.In, "[\"Black\", null]", QueryValidationErrorCode.InvalidValue, "value[1]")]
    [InlineData("Color", FilterOperator.Equal, "[\"Black\"]", QueryValidationErrorCode.InvalidValue, "value")]
    [InlineData("ProductID", FilterOperator.Equal, "\"abc\"", QueryValidationErrorCode.InvalidValue, "value")]
    [InlineData("ProductID", FilterOperator.Like, "\"6%\"", QueryValidationErrorCode.OperatorNotAllowed, "operator")]
    // A comparison would reveal the bytes one at a time, even if they are never returned.
    [InlineData("ThumbNailPhoto", FilterOperator.GreaterThan, "\"0x47\"", QueryValidationErrorCode.OperatorNotAllowed, "operator")]
    [InlineData("Comment", FilterOperator.Like, "\"%x%\"", QueryValidationErrorCode.OperatorNotAllowed, "operator")]
    public void ValidateFilters_WrongValue_ReturnsCodeAndPosition(string column, FilterOperator filterOperator, string? json, QueryValidationErrorCode expected, string position)
    {
        var (_, errors) = Validate(column, filterOperator, json);

        Assert.Equal([new QueryValidationError(expected, $"filters[0][0].{position}")], errors);
    }

    [Fact]
    public void ValidateFilters_InList_ReturnsConvertedValuesInOrder()
    {
        var (filters, _) = Validate("ProductID", FilterOperator.In, "[3, 1, 2]");

        Assert.Equal([3, 1, 2], filters[0][0].Values);
    }

    [Theory]
    [InlineData(QueryRequestValidator.MaxInValues, 0)]
    [InlineData(QueryRequestValidator.MaxInValues + 1, 1)]
    public void ValidateFilters_InListLength_IsLimited(int length, int expectedErrors)
    {
        var (_, errors) = Validate("ProductID", FilterOperator.In, JsonSerializer.Serialize(Enumerable.Range(1, length)));

        Assert.Equal(expectedErrors, errors.Count);
        Assert.All(errors, error => Assert.Equal(new QueryValidationError(QueryValidationErrorCode.TooManyValues, "filters[0][0].value"), error));
    }

    private static (IReadOnlyList<IReadOnlyList<ValidatedFilter>> Filters, List<QueryValidationError> Errors) Validate(string column, FilterOperator filterOperator, string? json)
    {
        JsonElement? value = json is null ? null : JsonElement.Parse(json);
        var request = new QueryTableRequest("SalesLT.Product", Columns: ["Color"], [[new QueryFilter(column, filterOperator, value)]], OrderBy: null, Top: null);
        var errors = new List<QueryValidationError>();

        return (QueryRequestValidator.ValidateFilters(request, _tableColumns, errors), errors);
    }
}
