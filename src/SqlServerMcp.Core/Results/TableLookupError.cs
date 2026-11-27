namespace SqlServerMcp.Core.Results;

/// <summary>
/// This error is a consequence of the resolution of a table name coming from describe_table (and, later, query_table).
/// <see cref="NotAllowed"/> and <see cref="NotFound"/> have different meanings in Core but they return the same message to the agent for security reasons.
/// DO NOT create a custom message for <see cref="NotAllowed"/> nor <see cref="NotFound"/>, because it would give away information about the database.
/// </summary>
public enum TableLookupError
{
    /// <summary>A malformed table name and <see cref="Security.TableName.TryParse"/> fails (e.g. with invalid characters).</summary>
    InvalidName,

    /// <summary>Table not in the <see cref="Security.TableAllowList"/>.</summary>
    NotAllowed,

    /// <summary>A table in the <see cref="Security.TableAllowList"/> but not shown by the database for various reasons (e.g. table deleted, table renamed, missing GRANT to the database dedicated user for the table). It's a configuration issue: it must be logged as a Warning</summary>
    NotFound
}
