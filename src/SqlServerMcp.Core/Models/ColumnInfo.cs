namespace SqlServerMcp.Core.Models;

/// <summary>
/// A column as returned to the agent by describe_table. The agent uses the column name and type to generate a structured request query for query_table.
/// </summary>
/// <param name="Name">The name of the column. The agent must use it as is in the generated requests.</param>
/// <param name="SqlType">The underlying SQL Server system type, in upper case, as it would appear in a CREATE TABLE statement (e.g. "INT", "NVARCHAR(50)", "DECIMAL(19,4)", "NVARCHAR(MAX)"); "UNKNOWN" when the type is not visible to the server's database login.</param>
/// <param name="IsNullable">A value indicating whether the column is nullable.</param>
/// <param name="Description">The MS_Description extended property, if any. It helps the agent pick the right column.</param>
/// <remarks>
/// <see cref="SqlType"/> never contains an alias (user-defined) type: a column declared as dbo.Name is reported as its base type, "NVARCHAR(50)".
/// Lengths are in characters, not bytes, so an NVARCHAR(50) column is reported as "NVARCHAR(50)", not "NVARCHAR(100)".
/// </remarks>
public sealed record ColumnInfo(string Name, string SqlType, bool IsNullable, string? Description);
