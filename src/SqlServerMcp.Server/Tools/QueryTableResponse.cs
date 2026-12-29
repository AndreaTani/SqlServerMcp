using SqlServerMcp.Core.Models;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// The rows as the agent sees them. The column names are written once and not in every row, because the agent pays for every token.
/// </summary>
/// <param name="Schema">Schema of the table.</param>
/// <param name="Table">Name of the table.</param>
/// <param name="Columns">The names of the columns, in the requested order.</param>
/// <param name="Rows">One list of values for each row, in the same order as <paramref name="Columns"/>.</param>
/// <param name="Truncated">True when there are more matching rows.</param>
/// <param name="Warnings">What the agent must know to read the result correctly; null, and so not sent, when there is nothing to say.</param>
internal sealed record QueryTableResponse(
    string Schema,
    string Table,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    bool Truncated,
    IReadOnlyList<string>? Warnings)
{
    public static QueryTableResponse From(QueryTableResult result, int maxRows)
    {
        var warnings = new List<string>();

        if (result.OmittedColumns.Count > 0)
        {
            warnings.Add($"Columns omitted because values of their type (binary, text without a length limit, unknown) are never returned: {string.Join(", ", result.OmittedColumns)}.");
        }

        if (result.Truncated)
        {
            warnings.Add($"There are more matching rows than the {result.Rows.Count} returned. Narrow the filters or, if you need more rows, raise top (maximum {maxRows}).");
        }

        return new QueryTableResponse(result.Schema, result.Table, result.Columns, result.Rows, result.Truncated, warnings.Count > 0 ? warnings : null);
    }
}
