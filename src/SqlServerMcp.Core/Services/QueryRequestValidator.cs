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
    /// Checks one condition: its column, then its operator. Returns null, after adding the errors, when it is not valid.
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

        return new ValidatedFilter(column, filter.Operator.Value, filter.Value);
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