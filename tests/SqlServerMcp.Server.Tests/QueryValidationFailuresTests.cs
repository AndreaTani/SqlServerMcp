using SqlServerMcp.Core.Results;
using SqlServerMcp.Server.Tools;

namespace SqlServerMcp.Server.Tests;

/// <summary>
/// Unit tests for <see cref="QueryValidationFailures"/>, without hosting the application.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public sealed class QueryValidationFailuresTests
{
    /// <summary>
    /// Every value of <see cref="QueryValidationErrorCode"/>, read at run time: a value added later is tested automatically.
    /// </summary>
    public static TheoryData<QueryValidationErrorCode> AllCodes => [.. Enum.GetValues<QueryValidationErrorCode>()];

    [Theory]
    [MemberData(nameof(AllCodes))]
    public void MessageFor_EveryCode_ReturnsMessage(QueryValidationErrorCode code)
    {
        Assert.False(string.IsNullOrWhiteSpace(QueryValidationFailures.MessageFor(code, maxRows: 100)));
    }

    [Fact]
    public void MessageFor_SeveralErrors_ReturnsOneLineForEachWithItsPosition()
    {
        var message = QueryValidationFailures.MessageFor(
            [
                new QueryValidationError(QueryValidationErrorCode.ColumnNotFound, "columns[2]"),
                new QueryValidationError(QueryValidationErrorCode.TopOutOfRange, "top")
            ],
            maxRows: 100);

        var lines = message.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("columns[2]: ", lines[1], StringComparison.Ordinal);
        Assert.Equal("top: must be between 1 and 100.", lines[2]);
    }
}
