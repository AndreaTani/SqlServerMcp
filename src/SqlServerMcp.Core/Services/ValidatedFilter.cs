using System.Text.Json;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// One condition of a query_table request after validation: the column exists and the operator is known.
/// </summary>
/// <param name="Column">The column as it is in the database.</param>
/// <param name="Operator">The comparison; always a defined value.</param>
/// <param name="Value">The value as sent by the agent; it reaches SQL Server only as a parameter.</param>
internal sealed record ValidatedFilter(ColumnRow Column, FilterOperator Operator, JsonElement? Value);
