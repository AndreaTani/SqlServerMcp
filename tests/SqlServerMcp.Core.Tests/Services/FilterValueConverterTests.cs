using System.Text.Json;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Services;

namespace SqlServerMcp.Core.Tests.Services;

[Trait(TestTraits.Category, TestCategories.Unit)]
public class FilterValueConverterTests
{
    /// <summary>
    /// The type of the column, the JSON sent by the agent and the expected .NET value: its type matters as much as its content.
    /// </summary>
    public static TheoryData<string, string, object> ValidValues => new()
    {
        { "tinyint", "255", (byte)255 },
        { "smallint", "-5", (short)-5 },
        { "int", "680", 680 },
        { "bigint", "5000000000", 5_000_000_000L },
        { "bit", "true", true },
        { "bit", "0", false },
        { "money", "1431.50", 1431.50m },
        { "decimal", "10", 10m },
        { "float", "0.1", 0.1d },
        { "real", "0.1", 0.1f },
        { "nvarchar", "\"Black\"", "Black" },
        // SQL syntax inside a text is just a text: it will be a parameter.
        { "varchar", "\"x'; DROP TABLE y; --\"", "x'; DROP TABLE y; --" },
        { "uniqueidentifier", "\"594539ca-4f20-4e06-a5e4-3e0a4b3a7c11\"", Guid.Parse("594539ca-4f20-4e06-a5e4-3e0a4b3a7c11") },
        { "date", "\"2008-06-01\"", new DateTime(2008, 6, 1) },
        { "datetime", "\"2008-06-01T13:30:00\"", new DateTime(2008, 6, 1, 13, 30, 0) },
        { "datetime2", "\"0001-01-01\"", new DateTime(1, 1, 1) },
        { "datetimeoffset", "\"2008-06-01T10:00:00\"", new DateTimeOffset(2008, 6, 1, 10, 0, 0, TimeSpan.Zero) },
        { "datetimeoffset", "\"2008-06-01T10:00:00+02:00\"", new DateTimeOffset(2008, 6, 1, 10, 0, 0, TimeSpan.FromHours(2)) },
        { "time", "\"13:30\"", new TimeSpan(13, 30, 0) }
    };

    [Theory]
    [MemberData(nameof(ValidValues))]
    public void TryConvert_ValidValue_ReturnsTypeOfTheColumn(string typeName, string json, object expected)
    {
        var converted = FilterValueConverter.TryConvert(Json(json), Column(typeName), out var value);

        Assert.True(converted);
        Assert.IsType(expected.GetType(), value);
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("int", "\"680\"")]
    [InlineData("int", "1.5")]
    [InlineData("int", "5000000000")]
    [InlineData("tinyint", "256")]
    [InlineData("bit", "2")]
    [InlineData("int", "true")]
    [InlineData("money", "1e400")]
    [InlineData("float", "1e400")]
    [InlineData("nvarchar", "5")]
    [InlineData("nvarchar", "null")]
    [InlineData("nvarchar", "[\"Black\"]")]
    [InlineData("nvarchar", "{}")]
    [InlineData("uniqueidentifier", "\"abc\"")]
    [InlineData("date", "\"01/06/2008\"")]
    [InlineData("date", "\"2008-06-01T10:00:00\"")]
    // DATETIME starts in 1753: SQL Server would fail on an earlier date.
    [InlineData("datetime", "\"1700-01-01\"")]
    // The result would depend on the time zone of the server.
    [InlineData("datetime", "\"2008-06-01T10:00:00+02:00\"")]
    [InlineData("time", "\"25:00\"")]
    [InlineData("varbinary", "\"0x00\"")]
    [InlineData(null, "\"x\"")]
    public void TryConvert_ValueThatDoesNotFit_ReturnsFalse(string? typeName, string json)
    {
        Assert.False(FilterValueConverter.TryConvert(Json(json), Column(typeName), out _));
    }

    [Theory]
    [InlineData(FilterValueConverter.MaxTextLength, true)]
    [InlineData(FilterValueConverter.MaxTextLength + 1, false)]
    public void TryConvert_TextLength_IsLimited(int length, bool expected)
    {
        var json = JsonSerializer.SerializeToElement(new string('x', length));

        Assert.Equal(expected, FilterValueConverter.TryConvert(json, Column("nvarchar"), out _));
    }

    private static JsonElement Json(string json)
    {
        return JsonElement.Parse(json);
    }

    private static ColumnRow Column(string? typeName)
    {
        return new ColumnRow(1, "Value", typeName, 100, 0, 0, IsNullable: true, Description: null);
    }
}
