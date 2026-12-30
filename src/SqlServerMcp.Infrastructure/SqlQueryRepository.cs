using System.Data;
using System.Data.SqlTypes;

using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Options;

namespace SqlServerMcp.Infrastructure;

/// <summary>
/// Runs the queries written by Core. It never changes their text: it only gives each parameter the right SQL type and reads the rows.
/// </summary>
/// <remarks>
/// Plain ADO.NET and not Dapper: the columns are known only at run time, so there is no type to map the rows to.
/// </remarks>
internal sealed class SqlQueryRepository(ISqlConnectionFactory connectionFactory, IOptions<SqlMcpOptions> options)
    : IQueryRepository
{
    /// <summary>The number SqlClient gives to its own timeout error; it is not an error of SQL Server.</summary>
    private const int TimeoutErrorNumber = -2;

    /// <inheritdoc />
    public async Task<IReadOnlyList<IReadOnlyList<object?>>> GetRowsAsync(SqlQuery query, CancellationToken cancellationToken)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = query.Text;
        command.CommandTimeout = options.Value.CommandTimeoutSeconds;

        foreach (var parameter in query.Parameters)
        {
            command.Parameters.Add(ToSqlParameter(parameter));
        }

        try
        {
            return await ReadRowsAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException exception) when (exception.Number == TimeoutErrorNumber)
        {
            throw new TimeoutException("The query took longer than the time limit.", exception);
        }
    }

    private static async Task<List<IReadOnlyList<object?>>> ReadRowsAsync(SqlCommand command, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = new object?[reader.FieldCount];

            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[i] = ReadValue(reader, i);
            }

            rows.Add(row);
        }

        return rows;
    }

    private static object? ReadValue(SqlDataReader reader, int index)
    {
        if (reader.IsDBNull(index))
        {
            return null;
        }

        return reader.GetProviderSpecificFieldType(index) == typeof(SqlDecimal)
            ? ToValue(reader.GetSqlDecimal(index))
            : reader.GetValue(index);
    }

    /// <summary>
    /// The parameter has the type of its column, so SQL Server does not have to convert the column and can use its indexes.
    /// </summary>
    internal static SqlParameter ToSqlParameter(SqlQueryParameter parameter)
    {
        var sqlParameter = new SqlParameter(parameter.Name, ToSqlDbType(parameter.TypeName)) { Value = parameter.Value };

        // Always the same size, whatever the length of the text: with a different size each time
        // SQL Server would keep a separate execution plan for every length.
        if (sqlParameter.SqlDbType == SqlDbType.VarChar)
        {
            sqlParameter.Size = 8000;
        }
        else if (sqlParameter.SqlDbType == SqlDbType.NVarChar)
        {
            sqlParameter.Size = 4000;
        }

        return sqlParameter;
    }

    private static SqlDbType ToSqlDbType(string typeName)
    {
        switch (typeName)
        {
            case "bit":
                return SqlDbType.Bit;
            case "tinyint":
                return SqlDbType.TinyInt;
            case "smallint":
                return SqlDbType.SmallInt;
            case "int":
                return SqlDbType.Int;
            case "bigint":
                return SqlDbType.BigInt;
            // MONEY too: a money parameter would round the value to 4 decimals and fail on a large one.
            case "decimal" or "numeric" or "money" or "smallmoney":
                return SqlDbType.Decimal;
            case "float":
                return SqlDbType.Float;
            case "real":
                return SqlDbType.Real;
            case "date":
                return SqlDbType.Date;
            case "time":
                return SqlDbType.Time;
            // SMALLDATETIME too: a smalldatetime parameter would drop the seconds of the value.
            case "datetime" or "smalldatetime":
                return SqlDbType.DateTime;
            case "datetime2":
                return SqlDbType.DateTime2;
            case "datetimeoffset":
                return SqlDbType.DateTimeOffset;
            case "uniqueidentifier":
                return SqlDbType.UniqueIdentifier;
            case "char" or "varchar":
                return SqlDbType.VarChar;
            case "nchar" or "nvarchar":
                return SqlDbType.NVarChar;
            default:
                // Not an expected failure: Core allows a value only on the types above.
                throw new ArgumentOutOfRangeException(nameof(typeName), typeName, "No parameter type for this column type.");
        }
    }

    /// <summary>
    /// A SQL Server DECIMAL has up to 38 digits, a .NET one up to 28: a number that does not fit is returned as text, with all its digits.
    /// Reading it as a .NET decimal would throw.
    /// </summary>
    internal static object ToValue(SqlDecimal number)
    {
        // Data holds the number in four 32-bit parts, a .NET decimal has room for three.
        var fits = number.Scale <= 28 && number.Data[3] == 0;

        return fits ? number.Value : number.ToString();
    }
}
