namespace SqlServerMcp.Core.Results;

/// <summary>
/// What is wrong in one point of a query_table request. The Server turns each value into a message for the agent.
/// </summary>
public enum QueryValidationErrorCode
{
    /// <summary>No columns were requested: the list is missing or empty. There is no "all columns" shortcut, on purpose.</summary>
    ColumnsRequired,

    /// <summary>More columns than the limit were requested. The single names are not checked.</summary>
    TooManyColumns,

    /// <summary>The column name is missing or does not follow the identifier rule (<see cref="Security.SqlIdentifier"/>).</summary>
    InvalidColumnName,

    /// <summary>The name is well formed, but the table has no such column.</summary>
    ColumnNotFound,

    /// <summary>The column was already requested, even if written with different letter case.</summary>
    DuplicateColumn,

    /// <summary>More conditions than the limit, counting all the groups. The single conditions are not checked.</summary>
    TooManyConditions,

    /// <summary>A group of conditions is missing or empty.</summary>
    EmptyFilterGroup,

    /// <summary>A condition inside a group is missing (null).</summary>
    MissingCondition,

    /// <summary>The operator is missing or is not one of <see cref="Models.FilterOperator"/>.</summary>
    InvalidOperator
}