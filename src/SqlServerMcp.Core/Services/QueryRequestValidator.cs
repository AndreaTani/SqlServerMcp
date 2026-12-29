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
            var columnName = request.Columns[i];
            if (!SqlIdentifier.IsValid(columnName))
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.InvalidColumnName, $"columns[{i}]"));
                continue;
            }

            var foundColumn = FindColumn(columnName, tableColumns);

            if (foundColumn is null)
            {
                errors.Add(new QueryValidationError(QueryValidationErrorCode.ColumnNotFound, $"columns[{i}]"));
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
    /// Finds a column by name: the exact spelling first, then ignoring case, because a case-sensitive database can have both Id and ID.
    /// </summary>
    private static ColumnRow? FindColumn(string columnName, IReadOnlyList<ColumnRow> tableColumns)
    {
        var found = tableColumns.Where(c => c.Name == columnName).FirstOrDefault() ??
                    tableColumns.Where(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        return found;
    }
}
