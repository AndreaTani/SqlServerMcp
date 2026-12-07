using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// Reads database metadata. Implemented in Infrastructure, mocked in tests.
/// </summary>
public interface ISchemaRepository
{
    /// <summary>
    /// Returns the user tables visible to the database login.
    /// </summary>
    Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the metadata rows of a table, in no particular order: Core sorts and groups them.
    /// </summary>
    /// <param name="table">An already validated table name. The allow-list check is done by Core before calling.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>
    /// The rows, or <see langword="null"/> if the table does not exist or is not visible to the database login.
    /// A table with no primary key or foreign keys returns empty lists, not <see langword="null"/>.
    /// </returns>
    Task<TableSchemaRows?> GetTableSchemaAsync(TableName table, CancellationToken cancellationToken);
}
