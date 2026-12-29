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

    /// <summary>None of the requested columns can be returned: they are all binary, very long or of unknown type.</summary>
    NoReadableColumns,

    /// <summary>More conditions than the limit, counting all the groups. The single conditions are not checked.</summary>
    TooManyConditions,

    /// <summary>A group of conditions is missing or empty.</summary>
    EmptyFilterGroup,

    /// <summary>A condition inside a group is missing (null).</summary>
    MissingCondition,

    /// <summary>The operator is missing or is not one of <see cref="Models.FilterOperator"/>.</summary>
    InvalidOperator,

    /// <summary>The operator cannot be used on this column: LIKE needs a text, and binary, very long or unknown types accept only IsNull and IsNotNull.</summary>
    OperatorNotAllowed,

    /// <summary>The operator needs a value and there is none. For a null value the agent must use IsNull.</summary>
    ValueRequired,

    /// <summary>IsNull and IsNotNull do not take a value.</summary>
    ValueNotAllowed,

    /// <summary>In needs a list with at least one value.</summary>
    ListRequired,

    /// <summary>More values than the limit in the list of In. The single values are not checked.</summary>
    TooManyValues,

    /// <summary>The value does not fit the type of the column.</summary>
    InvalidValue,

    /// <summary>More sort columns than the limit. The single columns are not checked.</summary>
    TooManySortColumns,

    /// <summary>An item of the sort order is missing (null).</summary>
    MissingSortColumn,

    /// <summary>The type of the column cannot be sorted: binary, very long or unknown types.</summary>
    ColumnNotSortable,

    /// <summary>The direction is not one of <see cref="Models.SortDirection"/>.</summary>
    InvalidDirection,

    /// <summary>The number of rows is less than 1 or more than the configured maximum.</summary>
    TopOutOfRange
}
