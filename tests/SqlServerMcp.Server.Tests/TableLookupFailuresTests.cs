using Microsoft.Extensions.Logging.Abstractions;

using SqlServerMcp.Core.Results;
using SqlServerMcp.Server.Tools;

namespace SqlServerMcp.Server.Tests;

/// <summary>
/// Unit tests for <see cref="TableLookupFailures"/>, without hosting the application.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public sealed class TableLookupFailuresTests
{
    /// <summary>
    /// Every value of <see cref="TableLookupError"/>, read at run time: a value added later is tested automatically.
    /// </summary>
    public static TheoryData<TableLookupError> AllErrors => [.. Enum.GetValues<TableLookupError>()];

    [Theory]
    [MemberData(nameof(AllErrors))]
    public void MessageFor_EveryError_ReturnsMessage(TableLookupError error)
    {
        // MessageFor has a discard arm, so the compiler does not report a missing value:
        // this test is what fails when a TableLookupError value has no message.
        var message = TableLookupFailures.MessageFor(error);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Theory]
    [MemberData(nameof(AllErrors))]
    public void Log_EveryError_DoesNotThrow(TableLookupError error)
    {
        // Log uses a switch statement, which the compiler never checks for completeness:
        // this test is what fails when a TableLookupError value has no log event.
        // NullLogger discards the events: here only the choice of the event matters, their content is checked end to end.
        var exception = Record.Exception(() => TableLookupFailures.Log(NullLogger.Instance, error, "SalesLT.Product", null));
        Assert.Null(exception);
    }
}
