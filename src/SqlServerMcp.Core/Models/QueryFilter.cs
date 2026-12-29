using System.Text.Json;

namespace SqlServerMcp.Core.Models;

/// <summary>
/// One condition of a query_table request, as sent by the agent and not validated yet.
/// </summary>
/// <param name="Column">The column to compare.</param>
/// <param name="Operator">The comparison. Nullable on purpose: with a plain enum a missing operator would silently become <see cref="FilterOperator.Equal"/>.</param>
/// <param name="Value">The value to compare with: a number, a string, a boolean, or a list for <see cref="FilterOperator.In"/>. Null for <see cref="FilterOperator.IsNull"/> and <see cref="FilterOperator.IsNotNull"/>.</param>
public sealed record QueryFilter(string? Column, FilterOperator? Operator, JsonElement? Value = null);
