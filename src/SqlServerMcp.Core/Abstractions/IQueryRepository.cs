namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// Runs the queries of query_table. Implemented in Infrastructure, mocked in tests.
/// </summary>
public interface IQueryRepository
{
    /// <summary>
    /// Runs the query and returns its rows, in the order given by the database.
    /// </summary>
    /// <param name="query">The query to run. Only Core can create one, after validating the request.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>One list of values for each row, in the order of the columns of the query; a database NULL is <see langword="null"/>.</returns>
    /// <exception cref="TimeoutException">The query took longer than the configured time limit and was stopped.</exception>
    Task<IReadOnlyList<IReadOnlyList<object?>>> GetRowsAsync(SqlQuery query, CancellationToken cancellationToken);
}
