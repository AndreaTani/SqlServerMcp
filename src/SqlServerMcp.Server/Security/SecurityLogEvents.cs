namespace SqlServerMcp.Server.Security;

/// <summary>
/// Provides event IDs for security-related log messages.
/// <para>Numbering:</para>
/// <list type="bullet">
///   <item><term>1000–1999</term><description>authentication</description></item>
///   <item><term>2000–2999</term><description>table access (table names sent by the agent to the tools)</description></item>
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
}
