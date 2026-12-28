namespace SqlServerMcp.Core.Models;

/// <summary>
/// The comparison operators the agent may use in a query_table filter. This is an allow-list: an operator not listed here does not exist.
/// The names are part of the tool's public contract, because the agent sees them in the input schema: renaming one breaks clients and prompts.
/// </summary>
public enum FilterOperator
{
    Equal,
    NotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    Like,
    In,
    IsNull,
    IsNotNull
}
