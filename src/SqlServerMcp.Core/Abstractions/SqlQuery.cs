namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// A SELECT statement ready to run, with its parameters.
/// </summary>
/// <remarks>
/// The constructor is internal: only Core can create a query, after validating the request.
/// The other projects can run one, but cannot write their own SQL and pass it off as validated.
/// </remarks>
public sealed class SqlQuery
{
    internal SqlQuery(string text, IReadOnlyList<SqlQueryParameter> parameters)
    {
        Text = text;
        Parameters = parameters;
    }

    /// <summary>The T-SQL text. It contains no value sent by the agent.</summary>
    public string Text { get; }

    /// <summary>The values, one for each parameter in the text.</summary>
    public IReadOnlyList<SqlQueryParameter> Parameters { get; }
}
