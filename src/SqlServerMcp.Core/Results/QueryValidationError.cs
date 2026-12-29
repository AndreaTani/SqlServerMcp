namespace SqlServerMcp.Core.Results;

/// <summary>
/// One validation error of a query_table request. It never contains the value sent by the agent, only where it was.
/// </summary>
/// <param name="Code">What is wrong.</param>
/// <param name="Position">Where it is, written by the server with the argument names of the tool, e.g. "columns[2]" (zero-based).</param>
public sealed record QueryValidationError(QueryValidationErrorCode Code, string Position);