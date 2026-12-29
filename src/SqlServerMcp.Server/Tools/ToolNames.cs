namespace SqlServerMcp.Server.Tools;

/// <summary>
/// The names of the MCP tools, as the agent sees them in tools/list and sends them in tools/call.
/// Use these constants in the McpServerTool attributes and in the tests, never string literals.
/// </summary>
/// <remarks>
/// The names are part of the public contract: renaming one breaks every client and prompt that uses it.
/// </remarks>
internal static class ToolNames
{
    /// <summary>The tool that lists the allowed tables.</summary>
    public const string ListTables = "list_tables";

    /// <summary>The tool that describes the columns and keys of an allowed table.</summary>
    public const string DescribeTable = "describe_table";

    /// <summary>The tool that reads the rows of an allowed table.</summary>
    public const string QueryTable = "query_table";
}