using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Applies the allow-list to what the repository returns.
/// The database permissions are the first line of defence; this is the second.
/// If someone grants the login more than intended, the agent still sees only the allowed rows.
/// </summary>
public sealed class SchemaService(ISchemaRepository repository, TableAllowList allowList)
{
    public async Task<IReadOnlyList<TableInfo>> ListTablesAsync(CancellationToken cancellationToken)
    {
        var tables = await repository.GetTablesAsync(cancellationToken).ConfigureAwait(false);

        return tables
            .Where(t => allowList.IsAllowed(t.Schema, t.Name))
            .OrderBy(t => t.Schema, StringComparer.Ordinal)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Receives the raw table name from a request; 
    /// returns <see cref="TableLookupError.InvalidName"/> if the format is invalid and <see cref="TableLookupError.NotAllowed"/> if the table is not on the allow-list; 
    /// returns <see cref="TableLookupError.NotFound"/> if the table is allowed but not visible to the database (a configuration problem);
    /// invalid or disallowed names never reach the repository; bad input produces an error, never an exception.
    /// </summary>
    public async Task<Result<TableDetails, TableLookupError>> DescribeTableAsync(string? tableName, CancellationToken cancellationToken)
    {
        if (!TableName.TryParse(tableName, out var requested))
        {
            return Result<TableDetails, TableLookupError>.Failure(TableLookupError.InvalidName);
        }

        if (!allowList.TryGetAllowed(requested, out var table))
        {
            return Result<TableDetails, TableLookupError>.Failure(TableLookupError.NotAllowed);
        }

        var rows = await repository.GetTableSchemaAsync(table, cancellationToken).ConfigureAwait(false);
        if (rows is null)
        {
            return Result<TableDetails, TableLookupError>.Failure(TableLookupError.NotFound);
        }

        var columns = rows.Columns
            .OrderBy(c => c.ColumnId)
            .Select(c => new ColumnInfo(
                Name: c.Name,
                SqlType: SqlTypeFormatter.Format(c.TypeName, c.MaxLength, c.Precision, c.Scale),
                IsNullable: c.IsNullable,
                Description: c.Description
            ))
            .ToList();

        var primaryKey = rows.PrimaryKeyColumns
            .OrderBy(c => c.KeyOrdinal)
            .Select(c => c.ColumnName)
            .ToList();

        var columnIds = rows.Columns.ToDictionary(c => c.Name, c => c.ColumnId, StringComparer.Ordinal);

        var foreignKeys = rows.ForeignKeyColumns
            .Where(fk => allowList.IsAllowed(fk.ReferencedSchema, fk.ReferencedTable))
            .GroupBy(fk => fk.ConstraintName)
            .Select(group => (
                Name: group.Key,
                Pairs: group.OrderBy(c => c.ConstraintColumnId).ToList()))
            .OrderBy(fk => columnIds[fk.Pairs[0].SourceColumn])
            .ThenBy(fk => fk.Name, StringComparer.Ordinal)
            .Select(fk => new ForeignKeyInfo(
                SourceColumns: fk.Pairs.Select(p => p.SourceColumn).ToList(),
                ReferencedTableSchema: fk.Pairs[0].ReferencedSchema,
                ReferencedTableName: fk.Pairs[0].ReferencedTable,
                ReferencedColumns: fk.Pairs.Select(p => p.ReferencedColumn).ToList()
            ))
            .ToList();

        return Result<TableDetails, TableLookupError>.Success(new TableDetails(
            Schema: table.Schema,
            Name: table.Name,
            Description: rows.Description,
            PrimaryKey: primaryKey,
            ForeignKeys: foreignKeys,
            Columns: columns
        ));
    }
}
