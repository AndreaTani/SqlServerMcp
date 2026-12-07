using Dapper;
using Microsoft.Extensions.Options;
using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Infrastructure;

/// <summary>
/// Static SQL, no string concatenation. 
/// sys.tables only returns tables the login has some permission on
/// so metadata is already limited by the database.
/// </summary>
internal sealed class SqlSchemaRepository(ISqlConnectionFactory connectionFactory, IOptions<SqlMcpOptions> options)
    : ISchemaRepository
{
    private const string ListTablesSql = """
        SELECT  s.name                      AS [Schema],
                t.name                      AS [Name],
                CAST(ep.value AS NVARCHAR(4000)) AS [Description]
        FROM    sys.tables  AS t
        JOIN    sys.schemas AS s ON s.schema_id = t.schema_id
        LEFT JOIN sys.extended_properties AS ep
                ON  ep.major_id = t.object_id
                AND ep.minor_id = 0
                AND ep.class = 1
                AND ep.name = N'MS_Description'
        WHERE   t.is_ms_shipped = 0;
        """;

    // One batch, one round trip: QueryMultipleAsync reads the result sets in the order below,
    // which is the order of the TableSchemaRows parameters. Do not add or reorder SELECTs.
    // If the table does not exist or the login cannot see it, @ObjectId is NULL and every
    // result set is empty: the repository turns zero columns into null.
    // No ORDER BY: rows come in no particular order, Core sorts them.
    private const string GetTableSchemaSql = """
        -- Same definition of "table" as the list_tables query: sys.tables, user tables only.
        DECLARE @ObjectId INT = (
            SELECT  t.object_id
            FROM    sys.tables AS t
            JOIN    sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE   s.name = @Schema
              AND   t.name = @Name
              AND   t.is_ms_shipped = 0);


        -- 1. Table description: zero rows when the table has none (no LEFT JOIN here), never a NULL row.
        SELECT  CAST(ep.value AS NVARCHAR(4000)) AS [Description]
        FROM    sys.extended_properties AS ep
        WHERE   ep.major_id = @ObjectId
          AND   ep.minor_id = 0
          AND   ep.class = 1
          AND   ep.name = N'MS_Description';


        -- 2. Columns. TypeName is the underlying system type, in lower case as stored in sys.types.
        SELECT      c.column_id                         AS [ColumnId],
                    c.name                              AS [Name],
                    COALESCE(st.name, ut.name)          AS [TypeName],
                    c.max_length                        AS [MaxLength],
                    c.precision                         AS [Precision],
                    c.scale                             AS [Scale],
                    c.is_nullable                       AS [IsNullable],
                    CAST(ep.value AS NVARCHAR(4000))    AS [Description]
        FROM        sys.columns                         AS c
        -- Alias types (e.g. dbo.Name) are invisible to a login without permissions on them, so the system type (st) gives the name.
        LEFT JOIN   sys.types                           AS ut ON ut.user_type_id = c.user_type_id
        -- CLR types (geography, geometry, hierarchyid) share system_type_id 240, which matches no user_type_id in sys.types, so the declared type (ut) gives the name.
        LEFT JOIN   sys.types                           AS st ON st.user_type_id = c.system_type_id
        LEFT JOIN   sys.extended_properties             AS ep ON ep.minor_id = c.column_id
                                                             AND ep.major_id = c.object_id
                                                             AND ep.class = 1
                                                             AND ep.name = N'MS_Description'
        WHERE       c.object_id = @ObjectId;


        -- 3. Primary key columns: empty when the table has no primary key.
        SELECT  c.name              AS [ColumnName],
                ic.key_ordinal      AS [KeyOrdinal]
        FROM    sys.indexes         AS i
        JOIN    sys.index_columns   AS ic ON i.object_id = ic.object_id
                                         AND i.index_id = ic.index_id
        JOIN    sys.columns         AS c ON i.object_id = c.object_id
                                        AND ic.column_id = c.column_id
        WHERE   i.object_id = @ObjectId
          AND   i.is_primary_key = 1;


        -- 4. Outgoing foreign keys, one row per column pair.
        -- Inner joins on the referenced side: keys to tables the login cannot see are dropped here;
        -- Core then drops keys to visible tables that are not in the allow-list.
        SELECT  fk.name                     AS [ConstraintName],
                fkc.constraint_column_id    AS [ConstraintColumnId],
                sc.name                     AS [SourceColumn],
                s.name                      AS [ReferencedSchema],
                t.name                      AS [ReferencedTable],
                dc.name                     AS [ReferencedColumn]
        FROM    sys.foreign_keys            AS fk
        JOIN    sys.foreign_key_columns     AS fkc ON fkc.constraint_object_id = fk.object_id
        -- constraint_column_id is the position of the pair inside the key, not a column_id:
        -- the columns are parent_column_id and referenced_column_id.
        JOIN    sys.columns                 AS sc ON sc.object_id = fk.parent_object_id
                                                 AND sc.column_id = fkc.parent_column_id
        JOIN    sys.columns                 AS dc ON dc.object_id = fk.referenced_object_id
                                                 AND dc.column_id = fkc.referenced_column_id
        JOIN    sys.tables                  AS t ON t.object_id = fk.referenced_object_id
        JOIN    sys.schemas                 AS s ON t.schema_id = s.schema_id
        WHERE   fk.parent_object_id = @ObjectId;
        """;

    /// <summary>
    /// Returns the user tables visible to the database login, in no particular order.
    /// </summary>
    public async Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.Create();

        var command = new CommandDefinition(
            ListTablesSql,
            commandTimeout: options.Value.CommandTimeoutSeconds,
            cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<TableInfo>(command).ConfigureAwait(false);
        return rows.AsList();
    }

    /// <inheritdoc />
    public async Task<TableSchemaRows?> GetTableSchemaAsync(TableName table, CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.Create();

        var command = new CommandDefinition(
            GetTableSchemaSql,
            // Property names become @Schema and @Name in GetTableSchemaSql.
            new { table.Schema, table.Name },
            commandTimeout: options.Value.CommandTimeoutSeconds,
            cancellationToken: cancellationToken);

        await using var results = await connection.QueryMultipleAsync(command).ConfigureAwait(false);

        // Read every result set in the batch order (see GetTableSchemaSql), then decide.
        var description = await results.ReadSingleOrDefaultAsync<string?>().ConfigureAwait(false);
        var columns = (await results.ReadAsync<ColumnRow>().ConfigureAwait(false)).AsList();
        var primaryKeyColumns = (await results.ReadAsync<PrimaryKeyColumnRow>().ConfigureAwait(false)).AsList();
        var foreignKeyColumns = (await results.ReadAsync<ForeignKeyColumnRow>().ConfigureAwait(false)).AsList();

        // A table always has at least one column: none means @ObjectId was NULL, so the table does not exist or the login cannot see it.
        return columns.Count == 0 ? null : new TableSchemaRows(description, columns, primaryKeyColumns, foreignKeyColumns);
    }
}
