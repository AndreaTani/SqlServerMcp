namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// One column pair of a foreign key, as returned by the repository. A composite key produces one row per pair; rows of the same key share ConstraintName.
/// </summary>
/// <param name="ConstraintName">The name of the foreign key constraint.</param>
/// <param name="ConstraintColumnId">1-based position of the column pair in the constraint, used to order the pairs.</param>
/// <param name="SourceColumn">The name of the source column in the foreign key constraint.</param>
/// <param name="ReferencedSchema">The schema of the referenced table.</param>
/// <param name="ReferencedTable">The name of the referenced table.</param>
/// <param name="ReferencedColumn">The name of the referenced column.</param>
public sealed record ForeignKeyColumnRow(
    string ConstraintName, 
    int ConstraintColumnId, 
    string SourceColumn, 
    string ReferencedSchema, 
    string ReferencedTable, 
    string ReferencedColumn);
