using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Turns what the repository returns into what the agent sees: validates table names,
/// applies the allow-list, and orders, groups and formats the raw rows.
/// </summary>
/// <remarks>
/// The database permissions are the first line of defence; the allow-list here is the second.
/// If someone grants the login more than intended, the agent still sees only allowed tables,
/// and foreign keys to tables outside the allow-list are omitted.
/// All ordering happens here, not in SQL: the repository returns rows in no particular order.
/// </remarks>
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
    /// Describes an allowed table, starting from the raw table name received in a request.
    /// The name is matched against the allow-list ignoring case; the repository and the result use
    /// the spelling from the allow-list. Columns come in definition order with formatted SQL types,
    /// the primary key in key order, and only outgoing foreign keys to allowed tables, ordered by
    /// their first source column and then by constraint name.
    /// </summary>
    /// <param name="tableName">The table name as sent by the agent ("Schema.Table"); may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the database call.</param>
    /// <returns>
    /// The table details on success; otherwise one of these errors:
    /// <list type="bullet">
    /// <item><description><see cref="TableLookupError.InvalidName"/>: the name format is invalid.</description></item>
    /// <item><description><see cref="TableLookupError.NotAllowed"/>: the table is not on the allow-list.</description></item>
    /// <item><description><see cref="TableLookupError.NotFound"/>: the table is allowed but not visible to the database (a configuration problem).</description></item>
    /// </list>
    /// </returns>
    /// <remarks>
    /// Invalid or disallowed names never reach the repository. Bad input produces an error, never an exception.
    /// </remarks>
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
