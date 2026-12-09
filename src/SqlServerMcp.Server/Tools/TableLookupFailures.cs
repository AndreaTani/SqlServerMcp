using System.Net;

using Microsoft.Extensions.Primitives;

using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Server.Security;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// What the agent sees, and what is logged, when a table name it sent cannot be resolved (a <see cref="TableLookupError"/>).
/// Shared by every tool that takes a table name: describe_table today, query_table later.
/// </summary>
/// <remarks>
/// The messages never repeat the value sent by the agent.
/// <see cref="TableLookupError.NotAllowed"/> and <see cref="TableLookupError.NotFound"/> get the same message on purpose:
/// different messages would reveal which tables exist in the database.
/// The log events use the IDs in <see cref="SecurityLogEvents"/> (2000–2999), documented in SECURITY.md.
/// </remarks>
internal static partial class TableLookupFailures
{
    /// <summary>
    /// Message for <see cref="TableLookupError.InvalidName"/>: explains the expected format,
    /// the same rule <see cref="TableName.TryParse"/> applies.
    /// </summary>
    public const string InvalidNameMessage = "The table name is not valid. Use 'Schema.Table' (e.g. 'SalesLT.Product'), where each part starts with an ASCII letter or an underscore, contains only ASCII letters, digits and underscores, and is at most 128 characters long. Call " + ToolNames.ListTables + " to see the available tables.";

    /// <summary>
    /// Message for both <see cref="TableLookupError.NotAllowed"/> and <see cref="TableLookupError.NotFound"/>:
    /// points the agent to <see cref="ToolNames.ListTables"/> without saying which of the two happened.
    /// </summary>
    public const string TableNotAvailableMessage = "The table is not available. Call " + ToolNames.ListTables + " to see the tables you can use.";

    /// <summary>Returns the message for the agent for a failed table lookup.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="error"/> has no message, because a value was added to <see cref="TableLookupError"/>
    /// without updating this method. This is a bug in the code, not an expected failure.
    /// </exception>
    public static string MessageFor(TableLookupError error)
    {
        return error switch
        {
            TableLookupError.InvalidName => InvalidNameMessage,
            TableLookupError.NotAllowed or TableLookupError.NotFound => TableNotAvailableMessage,
            // The compiler cannot check this arm: a new TableLookupError value compiles and lands here at run time.
            _ => throw new ArgumentOutOfRangeException(nameof(error), error, "No message for this TableLookupError value.")
        };
    }

    /// <summary>Writes the security log event for a failed table lookup, with the caller's IP address and User-Agent.</summary>
    /// <param name="logger">The logger of the calling tool.</param>
    /// <param name="error">The failure returned by Core.</param>
    /// <param name="tableName">The table name as sent by the agent. For <see cref="TableLookupError.InvalidName"/> only its length is logged.</param>
    /// <param name="httpContext">The current request; <see langword="null"/> logs an empty IP address and User-Agent.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="error"/> has no log event, because a value was added to <see cref="TableLookupError"/>
    /// without updating this method. This is a bug in the code, not an expected failure.
    /// </exception>
    public static void Log(ILogger logger, TableLookupError error, string? tableName, HttpContext? httpContext)
    {
        var remoteIpAddress = httpContext?.Connection.RemoteIpAddress;
        var userAgent = httpContext?.Request.Headers.UserAgent ?? StringValues.Empty;

        // For NotAllowed and NotFound, Core has already validated the name: parsing it again gives the trimmed form,
        // never the raw string, which could still end with a line break. For InvalidName it fails and table is not used.
        _ = TableName.TryParse(tableName, out var table);

        switch (error)
        {
            case TableLookupError.InvalidName:
                LogInvalidTableName(logger, tableName?.Length ?? 0, remoteIpAddress, userAgent);
                break;
            case TableLookupError.NotAllowed:
                LogTableNotAllowed(logger, table, remoteIpAddress, userAgent);
                break;
            case TableLookupError.NotFound:
                LogAllowedTableNotFound(logger, table, remoteIpAddress, userAgent);
                break;
            // A switch statement is never checked for completeness: a new TableLookupError value compiles and lands here at run time.
            default:
                throw new ArgumentOutOfRangeException(nameof(error), error, "No log event for this TableLookupError value.");
        }
    }

    [LoggerMessage(
        EventId = SecurityLogEvents.InvalidTableName,
        Level = LogLevel.Information,
        Message = "Invalid table name ({Length} characters) from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogInvalidTableName(ILogger logger, int length, IPAddress? remoteIpAddress, StringValues userAgent);

    [LoggerMessage(
        EventId = SecurityLogEvents.TableNotAllowed,
        Level = LogLevel.Information,
        Message = "Table {Table} is not allowed, requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogTableNotAllowed(ILogger logger, TableName table, IPAddress? remoteIpAddress, StringValues userAgent);

    [LoggerMessage(
        EventId = SecurityLogEvents.AllowedTableNotFound,
        Level = LogLevel.Warning,
        Message = "Allowed table {Table} was not found in the database or is not visible to its login, requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogAllowedTableNotFound(ILogger logger, TableName table, IPAddress? remoteIpAddress, StringValues userAgent);
}
