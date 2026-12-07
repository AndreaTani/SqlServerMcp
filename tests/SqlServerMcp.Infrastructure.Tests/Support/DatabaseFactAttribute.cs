namespace SqlServerMcp.Infrastructure.Tests.Support;

/// <summary>
/// A fact that runs only when a test database is configured (see <see cref="TestDatabase"/>);
/// otherwise xUnit reports it as skipped, not failed. xUnit 2 cannot skip a test at runtime,
/// so the decision is made when the attribute is created.
/// </summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(TestDatabase.ConnectionString()))
        {
            Skip = $"Test skipped because the {TestDatabase.ConnectionStringVariable} environment variable is not set or empty.";
        }
    }
}
