namespace SqlServerMcp.Core.Services;

/// <summary>
/// Formats a sys.type_name into a SQL name following these rules:
/// <para>A SQL type name must be uppercase.</para>
/// <para>All types with a length are returned with the length in characters (bytes for binary and varbinary), or MAX if the length is -1.</para>
/// <para>Decimal and numeric types are returned with their precision and scale.</para>
/// <para>Timestamp types are returned as ROWVERSION because TIMESTAMP is commonly read as a date: it is a binary row version counter.</para>
/// <para>All other types are returned with only the name in uppercase.</para>
/// </summary>
internal static class SqlTypeFormatter
{
    public static string Format(string typeName, short maxLength, byte precision, byte scale)
    {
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
