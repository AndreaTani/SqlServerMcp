using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// One column of the sort order after validation.
/// </summary>
/// <param name="Column">The column as it is in the database.</param>
/// <param name="Direction">The direction; always a defined value.</param>
internal sealed record ValidatedOrder(ColumnRow Column, SortDirection Direction);
