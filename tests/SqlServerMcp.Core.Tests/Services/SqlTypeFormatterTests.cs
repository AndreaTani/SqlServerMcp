using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class SqlTypeFormatterTests
{
    [Theory]
    [InlineData("int", 4, 10, 0, "INT")]
    [InlineData("money", 8, 19, 4, "MONEY")]
    [InlineData("bit", 1, 1, 0, "BIT")]
    [InlineData("uniqueidentifier", 16, 0, 0, "UNIQUEIDENTIFIER")]
    [InlineData("datetime2", 8, 27, 7, "DATETIME2")]
    [InlineData("varchar", 20, 0, 0, "VARCHAR(20)")]
    [InlineData("char", 10, 0, 0, "CHAR(10)")]
    [InlineData("binary", 16, 0, 0, "BINARY(16)")]
    [InlineData("nvarchar", 100, 0, 0, "NVARCHAR(50)")]
    [InlineData("nchar", 20, 0, 0, "NCHAR(10)")]
    [InlineData("varchar", -1, 0, 0, "VARCHAR(MAX)")]
    [InlineData("nvarchar", -1, 0, 0, "NVARCHAR(MAX)")]
    [InlineData("varbinary", -1, 0, 0, "VARBINARY(MAX)")]
    [InlineData("decimal", 9, 18, 2, "DECIMAL(18,2)")]
    [InlineData("numeric", 5, 5, 0, "NUMERIC(5,0)")]
    [InlineData("datetime", 8, 23, 3, "DATETIME")]
    [InlineData("smalldatetime", 4, 16, 0, "SMALLDATETIME")]
    [InlineData("text", 16, 0, 0, "TEXT")]
    [InlineData("ntext", 16, 0, 0, "NTEXT")]
    [InlineData("image", 16, 0, 0, "IMAGE")]
    [InlineData("xml", -1, 0, 0, "XML")]
    [InlineData("geography", -1, 0, 0, "GEOGRAPHY")]
    [InlineData("sql_variant", 8016, 0, 0, "SQL_VARIANT")]
    [InlineData("timestamp", 8, 0, 0, "ROWVERSION")]
    // null: a type the database login cannot see, e.g. a user-defined CLR type without permissions (see GetTableSchemaSql)
    [InlineData(null, 0, 0, 0, "UNKNOWN")]
    public void Format_ReturnsSqlServerTypeString(string? typeName, short maxLength, byte precision, byte scale, string expected)
    {
        Assert.Equal(expected, SqlTypeFormatter.Format(typeName, maxLength, precision, scale));
    }
}
