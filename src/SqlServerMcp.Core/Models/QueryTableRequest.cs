namespace SqlServerMcp.Core.Models;

/// <summary>
/// A query_table request as sent by the agent, not validated yet: any part of it can be null, including the items of the lists.
/// </summary>
/// <param name="TableName">The table to read, as "Schema.Table".</param>
/// <param name="Columns">The columns to return, in the requested order.</param>
/// <param name="Filters">Groups of conditions: AND inside a group, OR between the groups. Null means no filter.</param>
/// <param name="OrderBy">The requested sort order. Null means the server's default order.</param>
/// <param name="Top">The maximum number of rows to return. Null means the configured default.</param>
public sealed record QueryTableRequest(string? TableName, IReadOnlyList<string?>? Columns, IReadOnlyList<IReadOnlyList<QueryFilter?>?>? Filters, IReadOnlyList<QueryOrder?>? OrderBy, int? Top);
