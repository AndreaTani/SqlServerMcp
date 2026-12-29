namespace SqlServerMcp.Core.Services;

/// <summary>
/// The size limits of a query_table request. Public because the Server writes them in its messages for the agent.
/// </summary>
public static class QueryRequestLimits
{
    /// <summary>The maximum number of columns in one request: a huge list is rejected without checking it name by name.</summary>
    public const int MaxColumns = 50;

    /// <summary>The maximum number of conditions in one request, counting all the groups together.</summary>
    public const int MaxConditions = 10;

    /// <summary>The maximum number of values in the list of <see cref="Models.FilterOperator.In"/>.</summary>
    public const int MaxInValues = 50;

    /// <summary>The maximum number of columns in the sort order.</summary>
    public const int MaxSortColumns = 3;

    /// <summary>The number of rows returned when the request does not say how many, unless the configured maximum is lower.</summary>
    public const int DefaultRows = 20;
}
