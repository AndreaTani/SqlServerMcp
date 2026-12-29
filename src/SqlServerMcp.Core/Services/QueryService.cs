using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Runs a query_table request: finds the table, checks the request against its columns, writes the SQL and reads the rows.
/// </summary>
/// <remarks>
/// The order of the steps is the security of the tool, so it is decided here and not by the callers:
/// nothing reaches the database before the table is on the allow-list and the whole request is valid.
/// </remarks>
public sealed class QueryService(ISchemaRepository schemaRepository, IQueryRepository queryRepository, TableAllowList allowList, SqlMcpOptions options)
{
    /// <summary>The maximum number of validation errors returned together: more would only fill the context of the agent.</summary>
    public const int MaxErrors = 10;

    /// <summary>
    /// Runs the request and returns the rows, or the reason why it cannot run. Bad input produces an error, never an exception.
    /// </summary>
    public async Task<Result<QueryTableResult, QueryTableError>> QueryTableAsync(QueryTableRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var lookup = await TableLookup.FindAsync(request.TableName, allowList, schemaRepository, cancellationToken).ConfigureAwait(false);
        if (lookup.IsFailure)
        {
            return Result<QueryTableResult, QueryTableError>.Failure(QueryTableError.ForTable(lookup.Error.Value));
        }

        var table = lookup.Value;
        var tableColumns = table.Schema.Columns;
        var errors = new List<QueryValidationError>();

        var requestedColumns = QueryRequestValidator.ValidateColumns(request, tableColumns, errors);
        var filters = QueryRequestValidator.ValidateFilters(request, tableColumns, errors);
        var orderBy = QueryRequestValidator.ValidateOrderBy(request, tableColumns, errors);
        var top = QueryRequestValidator.ValidateTop(request, options.MaxRows, errors);

        // Columns that cannot be returned are left out of the SELECT: their values never leave the database.
        var columns = requestedColumns.Where(SqlColumnTypes.IsReadable).ToList();
        var omittedColumns = requestedColumns.Where(column => !SqlColumnTypes.IsReadable(column)).Select(column => column.Name).ToList();

        if (errors.Count == 0 && columns.Count == 0)
        {
            errors.Add(new QueryValidationError(QueryValidationErrorCode.NoReadableColumns, "columns"));
        }

        if (errors.Count > 0)
        {
            return Result<QueryTableResult, QueryTableError>.Failure(QueryTableError.ForRequest(errors.Take(MaxErrors).ToList()));
        }

        var primaryKeyColumns = table.Schema.PrimaryKeyColumns.OrderBy(column => column.KeyOrdinal).Select(column => column.ColumnName).ToList();
        var query = QueryBuilder.Build(new ValidatedQuery(table.Name, columns, filters, orderBy, primaryKeyColumns, top));

        var rows = await queryRepository.GetRowsAsync(query, cancellationToken).ConfigureAwait(false);

        return Result<QueryTableResult, QueryTableError>.Success(new QueryTableResult(
            Schema: table.Name.Schema,
            Table: table.Name.Name,
            Columns: columns.Select(column => column.Name).ToList(),
            // The query reads one row more than requested, only to know if there are others.
            Rows: rows.Take(top).ToList(),
            Truncated: rows.Count > top,
            OmittedColumns: omittedColumns));
    }
}
