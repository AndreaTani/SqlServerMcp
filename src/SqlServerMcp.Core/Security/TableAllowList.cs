namespace SqlServerMcp.Core.Security;

/// <summary>
/// The only tables an agent may see or query. Anything not listed here does not exist
/// as far as the agent is concerned, even if the database user could read it.
/// Matching is case-insensitive, like SQL Server's default collation.
/// </summary>
public sealed class TableAllowList
{
    private readonly Dictionary<string, TableName> _tablesByKey;

    public TableAllowList(IEnumerable<string> tableNames)
    {
        ArgumentNullException.ThrowIfNull(tableNames);

        Tables = tableNames
            .Select(TableName.Parse)
            .DistinctBy(Key, StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t.ToString(), StringComparer.OrdinalIgnoreCase)
            .ToList();

        _tablesByKey = Tables.ToDictionary(Key, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<TableName> Tables { get; }

    public bool IsAllowed(TableName table) => TryGetAllowed(table, out _);

    public bool IsAllowed(string schema, string name) =>
        TableName.TryParse($"{schema}.{name}", out var table) && IsAllowed(table);

    /// <summary>
    /// Looks up a table ignoring case and returns it as written in the allow-list.
    /// Callers should pass <paramref name="allowed"/> on to the database, not the requested name:
    /// on a case-sensitive collation only the configured spelling is guaranteed to match.
    /// </summary>
    public bool TryGetAllowed(TableName table, out TableName allowed) =>
        _tablesByKey.TryGetValue(Key(table), out allowed);

    private static string Key(TableName table) => table.ToString();
}
