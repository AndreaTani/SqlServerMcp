using SqlServerMcp.Core.Models;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Translates a <see cref="FilterOperator"/> into its T-SQL text.
/// The text always comes from this class, never from the agent: a request can only choose one of these fixed strings.
/// </summary>
internal static class FilterOperatorSql
{
    public static string ToSql(FilterOperator filterOperator)
    {
        string operatorString = filterOperator switch
        {
            FilterOperator.Equal => "=",
            FilterOperator.NotEqual => "<>",
            FilterOperator.LessThan => "<",
            FilterOperator.LessThanOrEqual => "<=",
            FilterOperator.GreaterThan => ">",
            FilterOperator.GreaterThanOrEqual => ">=",
            FilterOperator.Like => "LIKE",
            FilterOperator.In => "IN",
            FilterOperator.IsNull => "IS NULL",
            FilterOperator.IsNotNull => "IS NOT NULL",
            // Not an expected failure: a value without a SQL text is a bug in this class.
            _ => throw new ArgumentOutOfRangeException(nameof(filterOperator), filterOperator, "No SQL text for this FilterOperator value.")
        };

        return operatorString;
    }
}
