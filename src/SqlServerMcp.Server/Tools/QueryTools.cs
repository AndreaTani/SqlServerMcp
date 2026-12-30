using System.ComponentModel;
using System.Net;
using System.Text.Json;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;
using SqlServerMcp.Server.Security;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// The MCP tool that reads data. It stays thin: it describes the tool to the model, delegates to Core,
/// and turns the outcome into an answer for the agent and an event for the operator.
/// </summary>
[McpServerToolType]
public sealed partial class QueryTools(
    QueryService queryService, IOptions<SqlMcpOptions> options, ILogger<QueryTools> logger, IHttpContextAccessor httpContextAccessor)
{
    /// <summary>Message for a query stopped by the time limit: what the agent can change to make it faster.</summary>
    public const string TimedOutMessage = "The query took too long and was stopped. Add a filter on the primary key or on another selective column, and avoid Like patterns that start with %.";

    [McpServerTool(Name = ToolNames.QueryTable, ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Reads rows from one allowed table. You do not write SQL: you say which columns, filters and order you want, and the server writes the query. " +
        "Call describe_table first, to know the columns and their types. There are no joins: to combine tables, read one, then filter the other with In on the key values. " +
        "The result has the column names once and then one list of values for each row, in the same order. " +
        "When truncated is true there are more matching rows. Always read warnings, when present.")]
    public async Task<CallToolResult> QueryTableAsync(
        [Description("The table to read, as 'Schema.Table' (e.g. 'SalesLT.Product'), as returned by list_tables.")] string tableName,
        [Description("The names of the columns to return, at most 50. Ask only for the ones you need. Binary columns and texts without a length limit, such as NVARCHAR(MAX), are never returned.")] IReadOnlyList<string?> columns,
        [Description(
            "Optional. A list of groups of conditions: a row is returned when it matches all the conditions of at least one group (AND inside a group, OR between the groups). " +
            "For example [[A, B], [C]] means (A AND B) OR C. At most 10 conditions in all. " +
            "Each condition has a column, an operator and a value. In takes a list of values, at most 50: prefer it to many groups on the same column. " +
            "IsNull and IsNotNull take no value. Like uses the SQL wildcards % and _; a pattern that starts with % is slow on large tables. " +
            "Write numbers without quotes and dates as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm:ss'.")] IReadOnlyList<IReadOnlyList<QueryFilter?>?>? filters = null,
        [Description("Optional. At most 3 columns to sort by, each with a direction (Asc when missing). They do not have to be among the returned columns. Without it the rows come in primary key order.")] IReadOnlyList<QueryOrder?>? orderBy = null,
        [Description("Optional. How many rows to return, 20 when missing.")] int? top = null,
        CancellationToken cancellationToken = default)
    {
        var maxRows = options.Value.MaxRows;
        var httpContext = httpContextAccessor.HttpContext;

        Result<QueryTableResult, QueryTableError> result;

        try
        {
            result = await queryService.QueryTableAsync(new QueryTableRequest(tableName, columns, filters, orderBy, top), cancellationToken);
        }
        catch (TimeoutException)
        {
            // Only a valid request reaches the database, so the name can be parsed. The exception is handled here:
            // left to the SDK it would become an Error in the log and a generic text for the agent.
            _ = TableName.TryParse(tableName, out var table);
            LogQueryTimedOut(table, options.Value.CommandTimeoutSeconds, httpContext?.Connection.RemoteIpAddress, httpContext?.Request.Headers.UserAgent ?? StringValues.Empty);

            return TextResult(TimedOutMessage, isError: true);
        }

        if (result.IsFailure)
        {
            var error = result.Error.Value;

            if (error.IsTableError)
            {
                TableLookupFailures.Log(logger, error.TableError.Value, tableName, httpContext);
                return TextResult(TableLookupFailures.MessageFor(error.TableError.Value), isError: true);
            }

            QueryValidationFailures.Log(logger, error.ValidationErrors, tableName, httpContext);
            return TextResult(QueryValidationFailures.MessageFor(error.ValidationErrors, maxRows), isError: true);
        }

        if (result.Value.OmittedColumns.Count > 0)
        {
            LogColumnsOmitted(
                result.Value.Schema,
                result.Value.Table,
                result.Value.OmittedColumns,
                httpContext?.Connection.RemoteIpAddress,
                httpContext?.Request.Headers.UserAgent ?? StringValues.Empty);
        }

        return TextResult(JsonSerializer.Serialize(QueryTableResponse.From(result.Value, maxRows), McpJsonUtilities.DefaultOptions), isError: false);
    }

    private static CallToolResult TextResult(string text, bool isError)
    {
        return new CallToolResult
        {
            IsError = isError,
            Content = [new TextContentBlock { Text = text }],
        };
    }

    [LoggerMessage(
        EventId = SecurityLogEvents.ColumnsOmitted,
        Level = LogLevel.Information,
        Message = "Columns of table {Schema}.{Table} omitted from the result because of their type: {Columns}, requested from {RemoteIpAddress} ({UserAgent})")]
    private partial void LogColumnsOmitted(string schema, string table, IEnumerable<string> columns, IPAddress? remoteIpAddress, StringValues userAgent);

    [LoggerMessage(
        EventId = SecurityLogEvents.QueryTimedOut,
        Level = LogLevel.Warning,
        Message = "Query on table {Table} stopped after {Seconds} seconds, requested from {RemoteIpAddress} ({UserAgent})")]
    private partial void LogQueryTimedOut(TableName table, int seconds, IPAddress? remoteIpAddress, StringValues userAgent);
}
