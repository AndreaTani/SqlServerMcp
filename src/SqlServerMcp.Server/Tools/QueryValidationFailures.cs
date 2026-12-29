using System.Net;

using Microsoft.Extensions.Primitives;

using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;
using SqlServerMcp.Server.Security;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// What the agent sees, and what is logged, when a query_table request on an allowed table is not valid.
/// </summary>
/// <remarks>
/// Every line says where the problem is and how to correct it, and never repeats the value sent by the agent.
/// Saying that a column does not exist reveals nothing: the columns of an allowed table are already public through describe_table.
/// </remarks>
internal static partial class QueryValidationFailures
{
    /// <summary>Returns the message for the agent: one line for each error, as "position: what to do".</summary>
    public static string MessageFor(IReadOnlyList<QueryValidationError> errors, int maxRows)
    {
        var lines = errors.Select(error => $"{error.Position}: {MessageFor(error.Code, maxRows)}");

        return "The request is not valid. Correct these errors and try again:\n" + string.Join('\n', lines);
    }

    /// <summary>Returns the text for one error code.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="code"/> has no text, because a value was added to <see cref="QueryValidationErrorCode"/>
    /// without updating this method. This is a bug in the code, not an expected failure.
    /// </exception>
    public static string MessageFor(QueryValidationErrorCode code, int maxRows)
    {
        return code switch
        {
            QueryValidationErrorCode.ColumnsRequired => "list at least one column by name; there is no shortcut for all the columns.",
            QueryValidationErrorCode.TooManyColumns => $"too many columns, the maximum is {QueryRequestLimits.MaxColumns}.",
            QueryValidationErrorCode.InvalidColumnName => "not a valid column name. Use only the name, without the table, quotes or brackets.",
            QueryValidationErrorCode.ColumnNotFound => $"the column does not exist in the table. Call {ToolNames.DescribeTable} to see its columns.",
            QueryValidationErrorCode.DuplicateColumn => "the column is already in the list.",
            QueryValidationErrorCode.NoReadableColumns => "values of these columns are never returned (binary, text without a length limit, unknown type). Add at least one other column.",
            QueryValidationErrorCode.TooManyConditions => $"too many conditions, the maximum is {QueryRequestLimits.MaxConditions} in all the groups together. For many values of one column use In.",
            QueryValidationErrorCode.EmptyFilterGroup => "the group has no conditions. Remove it.",
            QueryValidationErrorCode.MissingCondition => "the condition is null. Remove it.",
            QueryValidationErrorCode.InvalidOperator => "the operator is missing or unknown. Use one of the operators in the tool's input schema.",
            QueryValidationErrorCode.OperatorNotAllowed => "the operator cannot be used on this column. Like needs a text column; binary columns, texts without a length limit and unknown types accept only IsNull and IsNotNull.",
            QueryValidationErrorCode.ValueRequired => "a value is required. To look for missing values use IsNull or IsNotNull.",
            QueryValidationErrorCode.ValueNotAllowed => "IsNull and IsNotNull do not take a value. Remove it.",
            QueryValidationErrorCode.ListRequired => "In needs a list with at least one value.",
            QueryValidationErrorCode.TooManyValues => $"too many values, the maximum is {QueryRequestLimits.MaxInValues}.",
            QueryValidationErrorCode.InvalidValue => "the value does not fit the type of the column. Write numbers without quotes, dates as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm:ss' without a time zone, and use a list only with In.",
            QueryValidationErrorCode.TooManySortColumns => $"too many columns, the maximum is {QueryRequestLimits.MaxSortColumns}.",
            QueryValidationErrorCode.MissingSortColumn => "the item is null. Remove it.",
            QueryValidationErrorCode.ColumnNotSortable => "a column of this type (binary, text without a length limit, unknown) cannot be used to sort.",
            QueryValidationErrorCode.InvalidDirection => "unknown direction. Use Asc or Desc.",
            QueryValidationErrorCode.TopOutOfRange => $"must be between 1 and {maxRows}.",
            // The compiler cannot check this arm: a new value compiles and lands here at run time. A test calls every value.
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, "No message for this QueryValidationErrorCode value.")
        };
    }

    /// <summary>Writes the security log event for a request that is not valid.</summary>
    public static void Log(ILogger logger, IReadOnlyList<QueryValidationError> errors, string? tableName, HttpContext? httpContext)
    {
        var remoteIpAddress = httpContext?.Connection.RemoteIpAddress;
        var userAgent = httpContext?.Request.Headers.UserAgent ?? StringValues.Empty;

        // Only codes and positions, both written by the server: never the values.
        var codesAndPositions = errors.Select(error => $"{error.Code} at {error.Position}");

        // Core has already found the table in the allow-list. Parsing again gives the trimmed name,
        // never the raw text, which could still end with a line break.
        _ = TableName.TryParse(tableName, out var table);

        LogInvalidRequest(logger, table, codesAndPositions, remoteIpAddress, userAgent);
    }

    [LoggerMessage(
        EventId = SecurityLogEvents.InvalidQueryRequest,
        Level = LogLevel.Information,
        Message = "Invalid query on table {Table}: {Errors}, requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogInvalidRequest(ILogger logger, TableName table, IEnumerable<string> errors, IPAddress? remoteIpAddress, StringValues userAgent);
}
