namespace SqlServerMcp.Server.Security;

/// <summary>
/// Provides event IDs for security-related log messages.
/// <para>Numbering:</para>
/// <list type="bullet">
///   <item><term>1000–1999</term><description>authentication</description></item>
///   <item><term>2000–2999</term><description>table access (table names and queries sent by the agent to the tools)</description></item>
///   <item><term>3000–3999</term><description>invalid MCP requests (requests that do not match tools/list)</description></item>
/// </list>
/// </summary>
public static class SecurityLogEvents
{
    /// <summary>
    /// A request to /mcp arrived without the API key header and was rejected.
    /// </summary>
    public const int MissingApiKeyHeader = 1001;

    /// <summary>
    /// A request to /mcp arrived with an incorrect API key and was rejected.
    /// </summary>
    public const int WrongApiKey = 1002;

    /// <summary>
    /// A tool received a table name that is not valid. Only its length is logged, never the value:
    /// it could contain line breaks (log injection) or very long text.
    /// </summary>
    public const int InvalidTableName = 2001;

    /// <summary>
    /// A tool received a valid table name that is not in the allow-list. Logged at Information:
    /// at Warning, anyone with the API key could fill the logs with warnings.
    /// </summary>
    public const int TableNotAllowed = 2002;

    /// <summary>
    /// A table in the allow-list was not found in the database, or is not visible to the database login.
    /// Logged at Warning: the allow-list does not match the database or its GRANTs, and the operator should fix the configuration.
    /// </summary>
    public const int AllowedTableNotFound = 2003;

    /// <summary>
    /// A query_table request asked for columns whose values are never returned (binary data, texts without a length limit, unknown types).
    /// Logged at Information: it is normal for an agent that asks for every column, but repeated requests show an interest in that data.
    /// </summary>
    public const int ColumnsOmitted = 2004;

    /// <summary>
    /// A query_table request on an allowed table was not valid. The codes and the positions of the errors are logged, never the values sent.
    /// </summary>
    public const int InvalidQueryRequest = 2005;

    /// <summary>
    /// A valid query_table request took longer than SqlMcp:CommandTimeoutSeconds and was stopped.
    /// Logged at Warning: it used the database for the whole time limit, so the operator may need an index, a smaller limit or fewer tables.
    /// </summary>
    public const int QueryTimedOut = 2006;

    /// <summary>
    /// A tools/call request named a tool that does not exist, or sent a name that is not a string.
    /// Logged at Warning: a real MCP client takes the tool names from tools/list and never sends this,
    /// so it points to a broken client or a probe. Only the length of the name is logged, never the value.
    /// </summary>
    public const int UnknownTool = 3001;

    /// <summary>
    /// A tools/call request did not send an argument that the tool's input schema marks as required.
    /// Logged at Warning: a real MCP client builds the arguments from the input schema and never sends this,
    /// so it points to a broken client or a probe. The tool and argument names come from the schema, not from the request.
    /// </summary>
    public const int MissingRequiredArgument = 3002;

    /// <summary>
    /// A tools/call request sent an argument that does not match the tool's input schema: a wrong type, or a name that does not exist. Only its position is logged, never what was sent.
    /// Logged at Information, unlike the other events of this group: a normal agent can write "10" instead of 10.
    /// </summary>
    public const int WrongArgument = 3003;
}
