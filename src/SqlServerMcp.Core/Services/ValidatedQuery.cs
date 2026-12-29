using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// A query_table request after validation: everything <see cref="QueryBuilder"/> needs to write the SQL.
/// </summary>
/// <param name="Table">The table, as written in the allow-list.</param>
/// <param name="Columns">The columns to return, in the requested order; only readable types (<see cref="SqlColumnTypes.IsReadable"/>).</param>
/// <param name="Filters">Groups of conditions: AND inside a group, OR between the groups. Empty means no filter.</param>
/// <param name="OrderBy">The requested sort order; may be empty.</param>
/// <param name="PrimaryKeyColumns">The names of the primary key columns, in key order; empty if the table has none.</param>
/// <param name="Top">The number of rows to return.</param>
internal sealed record ValidatedQuery(
    TableName Table,
    IReadOnlyList<ColumnRow> Columns,
    IReadOnlyList<IReadOnlyList<ValidatedFilter>> Filters,
    IReadOnlyList<ValidatedOrder> OrderBy,
    IReadOnlyList<string> PrimaryKeyColumns,
    int Top);
