using System.ComponentModel;
using System.Text.Json;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// MCP tools for exploring the database structure.
/// Tool classes stay thin: they describe the tool to the model and delegate to Core.
/// The descriptions are part of the product, because they are what the agent reads.
/// </summary>
[McpServerToolType]
public sealed class SchemaTools(SchemaService schemaService, ILogger<SchemaTools> logger, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = ToolNames.ListTables, ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Lists the SQL Server tables you are allowed to query, as schema, name and an optional description. " +
        "Call this first to discover what data exists. Only these tables can be used with the other tools.")]
    public Task<IReadOnlyList<TableInfo>> ListTablesAsync(CancellationToken cancellationToken) =>
        schemaService.ListTablesAsync(cancellationToken);

    [McpServerTool(Name = ToolNames.DescribeTable, ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Describes an allowed table: its columns in definition order (name, SQL Server type, nullability, optional description), " +
        "the primary key columns in key order, and the foreign keys from this table to other allowed tables. " +
        "Call it before querying a table, to learn its columns and how it relates to other tables. " +
        "ROWVERSION is a binary row version counter (formerly called TIMESTAMP), not a date. " +
        "UNKNOWN means the column's type is not visible to the server's database login.")]
    public async Task<CallToolResult> DescribeTableAsync(
        [Description("The table to describe, as 'Schema.Table' (e.g. 'SalesLT.Product'), as returned by list_tables.")] string tableName,
        CancellationToken cancellationToken)
    {
        var result = await schemaService.DescribeTableAsync(tableName, cancellationToken);

        if (result.IsFailure)
        {
            // The security event is for the operator; the agent only gets the fixed message below.
            TableLookupFailures.Log(logger, result.Error.Value, tableName, httpContextAccessor.HttpContext);

            // Expected failure: an error result with a fixed message, never an exception (see TableLookupFailures).
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = TableLookupFailures.MessageFor(result.Error.Value) }],
            };
        }

        // Same serializer options the SDK uses for list_tables: camelCase names, null properties omitted.
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = JsonSerializer.Serialize(result.Value, McpJsonUtilities.DefaultOptions) }],
        };
    }

    // Next tools (see backlog):
    //   query_table: structured filters turned into a parameterized SELECT TOP (n)
}
