namespace SqlServerMcp.Core.Models;

/// <summary>
/// The sort directions the agent may use in query_table. The names are part of the tool's public contract, like those of <see cref="FilterOperator"/>.
/// </summary>
public enum SortDirection
{
    Asc,
    Desc,
}
