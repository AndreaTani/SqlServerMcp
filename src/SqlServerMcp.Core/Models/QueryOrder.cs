namespace SqlServerMcp.Core.Models;

/// <summary>
/// One column of the requested sort order, as sent by the agent and not validated yet.
/// </summary>
/// <param name="Column">The column to sort by. It does not have to be one of the requested columns.</param>
/// <param name="Direction">The direction; ascending when missing, as in T-SQL.</param>
public sealed record QueryOrder(string? Column, SortDirection Direction = SortDirection.Asc);
