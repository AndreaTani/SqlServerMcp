using System.Data;
using System.Data.SqlTypes;

using SqlServerMcp.Core.Abstractions;

namespace SqlServerMcp.Infrastructure.Tests;

/// <summary>
/// The conversions of the repository that do not need a database.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public sealed class SqlQueryRepositoryValueTests
{
    [Theory]
    [InlineData("bit", SqlDbType.Bit)]
    [InlineData("tinyint", SqlDbType.TinyInt)]
    [InlineData("smallint", SqlDbType.SmallInt)]
    [InlineData("int", SqlDbType.Int)]
    [InlineData("bigint", SqlDbType.BigInt)]
    [InlineData("decimal", SqlDbType.Decimal)]
    [InlineData("numeric", SqlDbType.Decimal)]
    [InlineData("money", SqlDbType.Decimal)]
    [InlineData("smallmoney", SqlDbType.Decimal)]
    [InlineData("float", SqlDbType.Float)]
    [InlineData("real", SqlDbType.Real)]
    [InlineData("date", SqlDbType.Date)]
    [InlineData("time", SqlDbType.Time)]
    [InlineData("smalldatetime", SqlDbType.DateTime)]
    [InlineData("datetime", SqlDbType.DateTime)]
    [InlineData("datetime2", SqlDbType.DateTime2)]
    [InlineData("datetimeoffset", SqlDbType.DateTimeOffset)]
    [InlineData("uniqueidentifier", SqlDbType.UniqueIdentifier)]
    [InlineData("char", SqlDbType.VarChar)]
    [InlineData("varchar", SqlDbType.VarChar)]
    [InlineData("nchar", SqlDbType.NVarChar)]
    [InlineData("nvarchar", SqlDbType.NVarChar)]
    public void ToSqlParameter_EveryReadableType_HasTheTypeOfTheColumn(string typeName, SqlDbType expected)
    {
        var parameter = SqlQueryRepository.ToSqlParameter(new SqlQueryParameter("@p1", DBNull.Value, typeName));

        Assert.Equal("@p1", parameter.ParameterName);
        Assert.Equal(expected, parameter.SqlDbType);
    }

    [Theory]
    [InlineData("varchar", 8000)]
    [InlineData("nvarchar", 4000)]
    public void ToSqlParameter_Text_HasFixedSize(string typeName, int expected)
    {
        var parameter = SqlQueryRepository.ToSqlParameter(new SqlQueryParameter("@p1", "Black", typeName));

        Assert.Equal(expected, parameter.Size);
        Assert.Equal("Black", parameter.Value);
    }

    [Fact]
    public void ToValue_DecimalThatFits_ReturnsNumber()
    {
        // The type is NUMERIC(38,6), like SalesOrderDetail.LineTotal: what matters is the value, not the declared precision.
        var number = SqlDecimal.ConvertToPrecScale(new SqlDecimal(356.898m), 38, 6);

        Assert.Equal(356.898m, SqlQueryRepository.ToValue(number));
    }

    [Theory]
    [InlineData("99999999999999999999999999999999999999")]
    [InlineData("0.12345678901234567890123456789012345678")]
    public void ToValue_DecimalTooLargeForDotNet_ReturnsAllDigitsAsText(string digits)
    {
        Assert.Equal(digits, SqlQueryRepository.ToValue(SqlDecimal.Parse(digits)));
    }
}
