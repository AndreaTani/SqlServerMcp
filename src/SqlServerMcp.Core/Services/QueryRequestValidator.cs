using System.Text.Json;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Checks a query_table request against the columns of the table. Every method adds what it finds to the same list of errors,
/// so the agent can correct everything in one attempt.
/// </summary>
internal static class QueryRequestValidator
{
    /// <summary>The maximum number of columns in one request: a huge list is rejected without checking it name by name.</summary>
    public const int MaxColumns = 50;

    /// <summary>The maximum number of conditions in one request, counting all the groups together.</summary>
    public const int MaxConditions = 10;

    /// <summary>The maximum number of values in the list of <see cref="FilterOperator.In"/>.</summary>
    public const int MaxInValues = 50;

    /// <summary>The maximum number of columns in the sort order.</summary>
    public const int MaxSortColumns = 3;

    /// <summary>The number of rows returned when the request does not say how many, unless the configured maximum is lower.</summary>
    public const int DefaultRows = 20;

    /// <summary>
    /// Returns the requested columns as they are in the database, in the requested order. Use them only if no error was added.
    /// </summary>
    public static IReadOnlyList<ColumnRow> ValidateColumns(QueryTableRequest request, IReadOnlyList<ColumnRow> tableColumns, List<QueryValidationError> errors)
    {
        if (request.Columns == null || request.Columns.Count == 0)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.ColumnsRequired, "columns"));
            return [];
        }

        if (request.Columns.Count > MaxColumns)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.TooManyColumns, "columns"));
            return [];
        }

        var columns = new List<ColumnRow>();

        for (int i = 0; i < request.Columns.Count; i++)
        {
            var foundColumn = ValidateColumnName(request.Columns[i], $"columns[{i}]", tableColumns, errors);

            if (foundColumn is null)
            {
                continue;
            }

            if (columns.Contains(foundColumn))
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.DuplicateColumn, $"columns[{i}]"));
                continue;
            }

            columns.Add(foundColumn);
        }

        return columns;
    }

    /// <summary>
    /// Returns the groups of conditions (AND inside a group, OR between the groups). Use them only if no error was added.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<ValidatedFilter>> ValidateFilters(QueryTableRequest request, IReadOnlyList<ColumnRow> tableColumns, List<QueryValidationError> errors)
    {
        // Filters are optional: no list means no WHERE clause, not an error.
        if (request.Filters is null)
        {
            return [];
        }

        // The groups are counted too: a huge list of empty groups has no conditions to count.
        if (request.Filters.Count > MaxConditions || request.Filters.Sum(group => group?.Count ?? 0) > MaxConditions)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.TooManyConditions, "filters"));
            return [];
        }

        var validGroups = new List<IReadOnlyList<ValidatedFilter>>();

        for (int i = 0; i < request.Filters.Count; i++)
        {
            var group = request.Filters[i];

            if (group is null || group.Count == 0)
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.EmptyFilterGroup, $"filters[{i}]"));
                continue;
            }

            var validGroup = new List<ValidatedFilter>();

            for (int j = 0; j < group.Count; j++)
            {
                var validFilter = ValidateFilter(group[j], $"filters[{i}][{j}]", tableColumns, errors);

                if (validFilter is not null)
                {
                    validGroup.Add(validFilter);
                }
            }

            validGroups.Add(validGroup);
        }

        return validGroups;
    }

    /// <summary>
    /// Returns the requested sort order. Use it only if no error was added.
    /// </summary>
    public static IReadOnlyList<ValidatedOrder> ValidateOrderBy(QueryTableRequest request, IReadOnlyList<ColumnRow> tableColumns, List<QueryValidationError> errors)
    {
        // The order is optional, like the filters.
        if (request.OrderBy is null)
        {
            return [];
        }

        if (request.OrderBy.Count > MaxSortColumns)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.TooManySortColumns, "orderBy"));
            return [];
        }

        var validOrder = new List<ValidatedOrder>();

        for (int i = 0; i < request.OrderBy.Count; i++)
        {
            var order = request.OrderBy[i];
            var position = $"orderBy[{i}]";

            if (order is null)
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.MissingSortColumn, position));
                continue;
            }

            if (!Enum.IsDefined(order.Direction))
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidDirection, $"{position}.direction"));
            }

            var column = ValidateColumnName(order.Column, $"{position}.column", tableColumns, errors);

            if (column is null)
            {
                continue;
            }

            if (!SqlColumnTypes.IsReadable(column))
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.ColumnNotSortable, $"{position}.column"));
                continue;
            }

            // SQL Server refuses the same column twice in ORDER BY.
            if (validOrder.Any(valid => valid.Column == column))
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.DuplicateColumn, $"{position}.column"));
                continue;
            }

            validOrder.Add(new ValidatedOrder(column, order.Direction));
        }

        return validOrder;
    }

    /// <summary>
    /// Returns the number of rows to read; maxRows is the configured maximum (<see cref="Options.SqlMcpOptions.MaxRows"/>).
    /// A number over the maximum is an error and is not lowered silently:
    /// the agent would believe it has all the rows it asked for.
    /// </summary>
    public static int ValidateTop(QueryTableRequest request, int maxRows, List<QueryValidationError> errors)
    {
        if (request.Top is null)
        {
            return Math.Min(DefaultRows, maxRows);
        }

        if (request.Top < 1 || request.Top > maxRows)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.TopOutOfRange, "top"));
        }

        return request.Top.Value;
    }

    /// <summary>
    /// Checks one condition: its column, then its operator, then its value. Returns null, after adding the errors, when it is not valid.
    /// </summary>
    private static ValidatedFilter? ValidateFilter(QueryFilter? filter, string position, IReadOnlyList<ColumnRow> tableColumns, List<QueryValidationError> errors)
    {
        if (filter is null)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.MissingCondition, position));
            return null;
        }

        // No early return on a wrong column: the operator is checked anyway, so both errors reach the agent together.
        var column = ValidateColumnName(filter.Column, $"{position}.column", tableColumns, errors);

        // IsDefined: the SDK accepts any number as an operator, even one that is not in the enum.
        if (filter.Operator is null || !Enum.IsDefined(filter.Operator.Value))
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidOperator, $"{position}.operator"));
            return null;
        }

        if (column is null)
        {
            return null;
        }

        if (!IsOperatorAllowed(filter.Operator.Value, column))
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.OperatorNotAllowed, $"{position}.operator"));
            return null;
        }

        var values = ValidateValues(filter.Operator.Value, filter.Value, $"{position}.value", column, errors);

        return new ValidatedFilter(column, filter.Operator.Value, values);
    }

    private static bool IsOperatorAllowed(FilterOperator filterOperator, ColumnRow column)
    {
        // A comparison would reveal a binary value byte by byte without ever returning it: only IS NULL is safe.
        if (!SqlColumnTypes.IsReadable(column))
        {
            return filterOperator is FilterOperator.IsNull or FilterOperator.IsNotNull;
        }

        return filterOperator != FilterOperator.Like || SqlColumnTypes.IsText(column);
    }

    /// <summary>
    /// Checks how many values the operator needs (none, one or a list) and converts them to the type of the column.
    /// </summary>
    private static List<object> ValidateValues(FilterOperator filterOperator, JsonElement? value, string position, ColumnRow column, List<QueryValidationError> errors)
    {
        if (filterOperator is FilterOperator.IsNull or FilterOperator.IsNotNull)
        {
            if (value is not null)
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.ValueNotAllowed, position));
            }

            return [];
        }

        // Without this error "Color = null" would run and silently return no rows: in SQL nothing is equal to NULL.
        if (value is null || value.Value.ValueKind == JsonValueKind.Null)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.ValueRequired, position));
            return [];
        }

        if (filterOperator == FilterOperator.In)
        {
            return ValidateList(value.Value, position, column, errors);
        }

        if (!FilterValueConverter.TryConvert(value.Value, column, out var converted))
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidValue, position));
            return [];
        }

        return [converted];
    }

    private static List<object> ValidateList(JsonElement list, string position, ColumnRow column, List<QueryValidationError> errors)
    {
        var values = new List<object>();

        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.ListRequired, position));
            return values;
        }

        if (list.GetArrayLength() > MaxInValues)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.TooManyValues, position));
            return values;
        }

        var index = 0;

        foreach (var item in list.EnumerateArray())
        {
            if (FilterValueConverter.TryConvert(item, column, out var converted))
            {
                values.Add(converted);
            }
            else
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidValue, $"{position}[{index}]"));
            }

            index++;
        }

        return values;
    }

    /// <summary>
    /// Checks one column name, wherever it is in the request. Returns null, after adding the error, when it is not a column of the table.
    /// </summary>
    private static ColumnRow? ValidateColumnName(string? columnName, string position, IReadOnlyList<ColumnRow> tableColumns, List<QueryValidationError> errors)
    {
        if (!SqlIdentifier.IsValid(columnName))
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidColumnName, position));
            return null;
        }

        var foundColumn = FindColumn(columnName, tableColumns);

        if (foundColumn is null)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.ColumnNotFound, position));
        }

        return foundColumn;
    }

    /// <summary>
    /// Finds a column by name: the exact spelling first, then ignoring case, because a case-sensitive database can have both Id and ID.
    /// </summary>
    private static ColumnRow? FindColumn(string columnName, IReadOnlyList<ColumnRow> tableColumns)
    {
        var found = tableColumns.Where(c => c.Name == columnName).FirstOrDefault() ??
                    tableColumns.Where(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        return found;
    }
}
