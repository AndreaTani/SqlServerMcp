namespace SqlServerMcp.Core.Models;

/// <summary>
/// An outgoing foreign key of a table, as returned by describe_table. The agent can follow it in two steps: read the values of the source columns, then query the referenced table with query_table, filtering on the referenced columns.
/// </summary>
/// <param name="SourceColumns">Columns of the described table.</param>
/// <param name="ReferencedTableSchema">Schema of the table referenced by the foreign key.</param>
/// <param name="ReferencedTableName">Name of the table referenced by the foreign key.</param>
/// <param name="ReferencedColumns">List of columns in the referenced table.</param>
/// <remarks>
/// The constraint name is not included: the agent does not need it.
/// The two lists (<see cref="SourceColumns"/> and <see cref="ReferencedColumns"/>) have the same length: the element at index i of <see cref="SourceColumns"/> references the element at index i of <see cref="ReferencedColumns"/>. The order is the same as the order of the columns in the foreign key constraint, as defined in the database.
/// Only foreign keys whose referenced table is allowed are returned.
/// </remarks>
public sealed record ForeignKeyInfo(
    IReadOnlyList<string> SourceColumns,
    string ReferencedTableSchema,
    string ReferencedTableName,
    IReadOnlyList<string> ReferencedColumns);
