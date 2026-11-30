namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// The schema of a table, as returned by the repository. Rows are returned in no particular order: Core sorts and groups them.
/// </summary>
/// <param name="Description">MS_Description of the table; null if not set.</param>
/// <param name="Columns">Columns in the table</param>
/// <param name="PrimaryKeyColumns">Primary key columns in the table. Empty if the table has no primary key.</param>
/// <param name="ForeignKeyColumns">Foreign key columns in the table. One row per column pair of each outgoing foreign key; empty if there are none.</param>
public sealed record TableSchemaRows(
    string? Description, 
    IReadOnlyList<ColumnRow> Columns, 
    IReadOnlyList<PrimaryKeyColumnRow> PrimaryKeyColumns, 
    IReadOnlyList<ForeignKeyColumnRow> ForeignKeyColumns);
