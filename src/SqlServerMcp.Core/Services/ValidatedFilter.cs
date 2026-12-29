using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// One condition of a query_table request after validation: the column exists, the operator is known and the values fit the column.
/// </summary>
/// <param name="Column">The column as it is in the database.</param>
/// <param name="Operator">The comparison; always a defined value.</param>
/// <param name="Values">The values, already in the .NET type that matches the column: none for IsNull and IsNotNull, one or more for In, one for the others. They reach SQL Server only as parameters.</param>
internal sealed record ValidatedFilter(ColumnRow Column, FilterOperator Operator, IReadOnlyList<object> Values);
