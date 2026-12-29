namespace SqlServerMcp.Core.Models;

/// <summary>
/// The rows read by query_table.
/// </summary>
/// <param name="Schema">Schema of the table, as written in the allow-list.</param>
/// <param name="Table">Name of the table, as written in the allow-list.</param>
/// <param name="Columns">The names of the returned columns, in the requested order.</param>
/// <param name="Rows">One list of values for each row, in the same order as <paramref name="Columns"/>.</param>
/// <param name="Truncated">True when the table has more matching rows than the ones returned.</param>
/// <param name="OmittedColumns">The requested columns that were not read, because values of their type are never returned (binary data, texts without a length limit, unknown types).</param>
public sealed record QueryTableResult(
    string Schema,
    string Table,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    bool Truncated,
    IReadOnlyList<string> OmittedColumns);
