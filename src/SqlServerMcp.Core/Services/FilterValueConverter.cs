using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

using SqlServerMcp.Core.Abstractions;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Converts a JSON value sent by the agent into the .NET type that matches the column.
/// A value that does not fit is found here, as a clear validation error, instead of in SQL Server, as a failed conversion.
/// </summary>
internal static class FilterValueConverter
{
    /// <summary>The longest text accepted as a value: the maximum length of an NVARCHAR(n) parameter.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>The first year of SQL Server's DATETIME type.</summary>
    private const int MinDateTimeYear = 1753;

    private static readonly string[] _timeFormats = ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];

    /// <summary>
    /// Returns false when the value does not fit the column. No conversion between JSON types: "10" is a text, not a number.
    /// </summary>
    public static bool TryConvert(JsonElement json, ColumnRow column, [NotNullWhen(true)] out object? value)
    {
        value = json.ValueKind switch
        {
            JsonValueKind.Number => FromNumber(json, column.TypeName),
            JsonValueKind.String => FromString(json, column),
            JsonValueKind.True or JsonValueKind.False when column.TypeName == "bit" => json.GetBoolean(),
            _ => null
        };

        return value is not null;
    }

    private static object? FromNumber(JsonElement json, string? typeName)
    {
        switch (typeName)
        {
            case "tinyint":
                return json.TryGetByte(out var tinyInt) ? tinyInt : null;
            case "smallint":
                return json.TryGetInt16(out var smallInt) ? smallInt : null;
            case "int":
                return json.TryGetInt32(out var integer) ? integer : null;
            case "bigint":
                return json.TryGetInt64(out var bigInt) ? bigInt : null;
            case "bit":
                return json.TryGetByte(out var bit) && bit <= 1 ? bit == 1 : null;
            case "decimal" or "numeric" or "money" or "smallmoney":
                return json.TryGetDecimal(out var number) ? number : null;
            // IsFinite: a number too large for the type is read as infinity, which SQL Server does not accept.
            case "float":
                return json.TryGetDouble(out var real) && double.IsFinite(real) ? real : null;
            case "real":
                return json.TryGetSingle(out var single) && float.IsFinite(single) ? single : null;
            default:
                return null;
        }
    }

    private static object? FromString(JsonElement json, ColumnRow column)
    {
        if (SqlColumnTypes.IsText(column))
        {
            var text = json.GetString();
            return text?.Length <= MaxTextLength ? text : null;
        }

        switch (column.TypeName)
        {
            case "uniqueidentifier":
                return json.TryGetGuid(out var guid) ? guid : null;
            case "time":
                return TimeOnly.TryParseExact(json.GetString(), _timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time.ToTimeSpan() : null;
            case "date":
                return TryGetDateTime(json, out var date) && date.TimeOfDay == TimeSpan.Zero ? date : null;
            case "datetime" or "smalldatetime":
                return TryGetDateTime(json, out var oldDateTime) && oldDateTime.Year >= MinDateTimeYear ? oldDateTime : null;
            case "datetime2":
                return TryGetDateTime(json, out var dateTime) ? dateTime : null;
            case "datetimeoffset":
                // Without an offset the value is read as UTC, not in the time zone of the server.
                if (TryGetDateTime(json, out var utc))
                {
                    return new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
                }

                return json.TryGetDateTimeOffset(out var dateTimeOffset) ? dateTimeOffset : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Reads an ISO 8601 date, with or without the time. An offset other than Z is refused (Kind is Local):
    /// .NET would convert it to the time zone of the server, so the same request would give different rows on different machines.
    /// </summary>
    private static bool TryGetDateTime(JsonElement json, out DateTime value)
    {
        return json.TryGetDateTime(out value) && value.Kind != DateTimeKind.Local;
    }
}
