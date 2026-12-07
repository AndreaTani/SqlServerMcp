namespace SqlServerMcp.Core.Services;

/// <summary>
/// Formats a type name from sys.types, with its length, precision and scale, into the SQL type string returned to the agent:
/// <para>A SQL type name must be uppercase.</para>
/// <para>All types with a length are returned with the length in characters (bytes for binary and varbinary), or MAX if the length is -1.</para>
/// <para>Decimal and numeric types are returned with their precision and scale.</para>
/// <para>Timestamp types are returned as ROWVERSION because TIMESTAMP is commonly read as a date: it is a binary row version counter.</para>
/// <para>A null type name (a type the database login cannot see) is returned as UNKNOWN.</para>
/// <para>All other types are returned with only the name in uppercase.</para>
/// </summary>
internal static class SqlTypeFormatter
{
    /// <summary>
    /// Returned when the type name is null because the database login cannot see the column's type.
    /// </summary>
    internal const string UnknownTypeName = "UNKNOWN";

    public static string Format(string? typeName, short maxLength, byte precision, byte scale)
    {
        if (typeName is null)
        {
            return UnknownTypeName;
        }

        var name = typeName.ToUpperInvariant();

        return name switch
        {
            "TIMESTAMP" => "ROWVERSION",
            "CHAR" or "VARCHAR" or "BINARY" or "VARBINARY" => maxLength == -1 ? $"{name}(MAX)" : $"{name}({maxLength})",
            "NCHAR" or "NVARCHAR" => maxLength == -1 ? $"{name}(MAX)" : $"{name}({maxLength / 2})",
            "DECIMAL" or "NUMERIC" => $"{name}({precision},{scale})",
            _ => name
        };
    }
}
