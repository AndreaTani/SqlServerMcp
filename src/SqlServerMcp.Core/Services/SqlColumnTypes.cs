using SqlServerMcp.Core.Abstractions;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Decides what query_table may do with a column, from the raw type in <see cref="ColumnRow"/> (never from the text made for the agent).
/// It is an allow-list: a type not listed here, including types added by future versions of SQL Server, stays out until someone decides.
/// </summary>
internal static class SqlColumnTypes
{
    /// <summary>In <see cref="ColumnRow.MaxLength"/>, the length of the (MAX) types.</summary>
    private const short MaxLengthMarker = -1;

    /// <summary>
    /// True when the values of the column can be returned, compared and sorted. False for binary data, which must never leave the database,
    /// for texts without a length limit, and for unknown types: for those only IS NULL and IS NOT NULL are allowed.
    /// </summary>
    public static bool IsReadable(ColumnRow column)
    {
        if (IsText(column))
        {
            return column.MaxLength != MaxLengthMarker;
        }

        return column.TypeName is
            "bit" or "tinyint" or "smallint" or "int" or "bigint" or
            "decimal" or "numeric" or "money" or "smallmoney" or "float" or "real" or
            "date" or "time" or "smalldatetime" or "datetime" or "datetime2" or "datetimeoffset" or
            "uniqueidentifier";
    }

    /// <summary>True for the character types with a length, the only ones LIKE can be used on.</summary>
    public static bool IsText(ColumnRow column)
    {
        return column.TypeName is "char" or "varchar" or "nchar" or "nvarchar";
    }
}
