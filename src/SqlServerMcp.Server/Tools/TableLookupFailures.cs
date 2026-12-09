using SqlServerMcp.Core.Results;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Server.Tools;

/// <summary>
/// What the agent sees when a table name it sent cannot be resolved (a <see cref="TableLookupError"/>).
/// Shared by every tool that takes a table name: describe_table today, query_table later.
/// </summary>
/// <remarks>
/// The messages never repeat the value sent by the agent.
/// <see cref="TableLookupError.NotAllowed"/> and <see cref="TableLookupError.NotFound"/> get the same message on purpose:
/// different messages would reveal which tables exist in the database.
/// </remarks>
internal static class TableLookupFailures
{
    /// <summary>
    /// Message for <see cref="TableLookupError.InvalidName"/>: explains the expected format,
    /// the same rule <see cref="TableName.TryParse"/> applies.
    /// </summary>
    public const string InvalidNameMessage = "The table name is not valid. Use 'Schema.Table' (e.g. 'SalesLT.Product'), where each part starts with an ASCII letter or an underscore, contains only ASCII letters, digits and underscores, and is at most 128 characters long. Call " + ToolNames.ListTables + " to see the available tables.";

    /// <summary>
    /// Message for both <see cref="TableLookupError.NotAllowed"/> and <see cref="TableLookupError.NotFound"/>:
    /// points the agent to <see cref="ToolNames.ListTables"/> without saying which of the two happened.
    /// </summary>
    public const string TableNotAvailableMessage = "The table is not available. Call " + ToolNames.ListTables + " to see the tables you can use.";

    /// <summary>Returns the message for the agent for a failed table lookup.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="error"/> has no message, because a value was added to <see cref="TableLookupError"/>
    /// without updating this method. This is a bug in the code, not an expected failure.
    /// </exception>
    public static string MessageFor(TableLookupError error)
    {
        return error switch
        {
            TableLookupError.InvalidName => InvalidNameMessage,
            TableLookupError.NotAllowed or TableLookupError.NotFound => TableNotAvailableMessage,
            // The compiler cannot check this arm: a new TableLookupError value compiles and lands here at run time.
            _ => throw new ArgumentOutOfRangeException(nameof(error), error, "No message for this TableLookupError value.")
        };

    }
}
