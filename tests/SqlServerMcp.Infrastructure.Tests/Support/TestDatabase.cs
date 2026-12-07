namespace SqlServerMcp.Infrastructure.Tests.Support;

/// <summary>
/// Where the database tests find their SQL Server. The connection string is read from an environment variable,
/// never from the repository: it contains a password. It should use the mcp_reader login, so that the tests see
/// exactly what the server sees (tables and types without permissions are invisible).
/// </summary>
public static class TestDatabase
{
    /// <summary>Name of the environment variable holding the test connection string.</summary>
    public const string ConnectionStringVariable = "SQLSERVERMCP_TEST_CONNECTION_STRING";

    /// <summary>The test connection string, or null when the variable is not set.</summary>
    public static string? ConnectionString()
    {
        return Environment.GetEnvironmentVariable(ConnectionStringVariable);
    }
}
