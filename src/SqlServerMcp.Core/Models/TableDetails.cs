namespace SqlServerMcp.Core.Models;

/// <summary>
/// A table as returned to the agent by describe_table.
/// </summary>
/// <param name="Schema">Schema name.</param>
/// <param name="Name">Table name.</param>
/// <param name="Description">The MS_Description extended property like in <see cref="TableInfo"/>, if any. It helps to see what the table contains.</param>
/// <param name="Columns">List of <see cref="ColumnInfo"/> in the table. The list is in the order the columns are defined in the table.</param>
/// <param name="PrimaryKey">List of primary key columns in key order (the order of the columns in the primary key constraint). Never null. Empty if the table has no primary key.</param>
/// <param name="ForeignKeys">List of <see cref="ForeignKeyInfo"/>. Only foreign keys whose referenced table is allowed. Never null. Empty if the table has no foreign keys or none of them references an allowed table.</param>
public sealed record TableDetails(
    string Schema,
    string Name,
    string? Description,
    IReadOnlyList<ColumnInfo> Columns,
    IReadOnlyList<string> PrimaryKey,
    IReadOnlyList<ForeignKeyInfo> ForeignKeys);
