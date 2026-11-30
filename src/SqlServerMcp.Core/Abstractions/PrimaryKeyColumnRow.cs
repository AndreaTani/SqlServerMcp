namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// One column of a primary key, as returned by the repository.
/// </summary>
/// <param name="ColumnName">The name of the column.</param>
/// <param name="KeyOrdinal">1-based position of the column in the primary key, used to order the key columns.</param>
public sealed record PrimaryKeyColumnRow(
    string ColumnName, 
    byte KeyOrdinal);
