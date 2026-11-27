using SqlServerMcp.Core.Results;

namespace SqlServerMcp.Core.Tests.Results;

[Trait(TestTraits.Category, TestCategories.Unit)]
public sealed class ResultTests
{
    private readonly string _value = "value";

    [Fact]
    public void Success_WithValue_HasValueAndNoError()
    {
        var result = Result<string, TableLookupError>.Success(_value);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal("value", result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_WithError_HasErrorAndNoValue()
    {
        var result = Result<string, TableLookupError>.Failure(TableLookupError.NotAllowed);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Equal(TableLookupError.NotAllowed, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public void Success_NullValue_ThrowsArgumentNullException()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => Result<string, TableLookupError>.Success(null!));

        Assert.Equal(_value, exception.ParamName);
    }
}
