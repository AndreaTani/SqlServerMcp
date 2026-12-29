using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// The only way from a table name sent by the agent to a table of the database: name format, then allow-list, then metadata.
/// Every tool that receives a table name goes through here, so none of them can skip the allow-list.
/// </summary>
internal static class TableLookup
{
    /// <summary>
    /// Returns the table, written as in the allow-list, with its metadata. Invalid or disallowed names never reach the repository.
    /// </summary>
    public static async Task<Result<AllowedTable, TableLookupError>> FindAsync(
        string? tableName, TableAllowList allowList, ISchemaRepository repository, CancellationToken cancellationToken)
    {
        if (!TableName.TryParse(tableName, out var requested))
        {
            return Result<AllowedTable, TableLookupError>.Failure(TableLookupError.InvalidName);
        }

        if (!allowList.TryGetAllowed(requested, out var table))
        {
            return Result<AllowedTable, TableLookupError>.Failure(TableLookupError.NotAllowed);
        }

        var rows = await repository.GetTableSchemaAsync(table, cancellationToken).ConfigureAwait(false);
        if (rows is null)
        {
            return Result<AllowedTable, TableLookupError>.Failure(TableLookupError.NotFound);
        }

        return Result<AllowedTable, TableLookupError>.Success(new AllowedTable(table, rows));
    }
}

/// <summary>
/// A table that passed <see cref="TableLookup"/>.
/// </summary>
/// <param name="Name">The name as written in the allow-list.</param>
/// <param name="Schema">The metadata rows, in no particular order.</param>
internal sealed record AllowedTable(TableName Name, TableSchemaRows Schema);
