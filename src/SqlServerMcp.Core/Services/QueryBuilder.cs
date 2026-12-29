using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Security;

namespace SqlServerMcp.Core.Services;

/// <summary>
/// Writes the SELECT statement for a validated request. The text is made only of fixed strings and of names that come from the allow-list or the database,
/// always quoted. Every value becomes a parameter.
/// </summary>
internal static class QueryBuilder
{
    public static SqlQuery Build(ValidatedQuery query)
    {
        var parameters = new List<SqlQueryParameter>();

        // One row more than requested: if it arrives, the result was truncated. It is cheaper than a separate COUNT.
        var top = AddParameter(query.Top + 1, "int", parameters);

        var lines = new List<string>
        {
            $"SELECT TOP ({top}) {string.Join(", ", query.Columns.Select(column => SqlIdentifier.Quote(column.Name)))}",
            $"FROM {query.Table.ToQuotedIdentifier()}"
        };

        if (query.Filters.Count > 0)
        {
            lines.Add($"WHERE {BuildWhere(query.Filters, parameters)}");
        }

        var orderBy = BuildOrderBy(query);

        if (orderBy.Count > 0)
        {
            lines.Add($"ORDER BY {string.Join(", ", orderBy)}");
        }

        return new SqlQuery(string.Join('\n', lines) + ";", parameters);
    }

    /// <summary>
    /// (a AND b) OR (c AND d). The parentheses are always written, even for a single group.
    /// </summary>
    private static string BuildWhere(IReadOnlyList<IReadOnlyList<ValidatedFilter>> groups, List<SqlQueryParameter> parameters)
    {
        var groupTexts = new List<string>();

        foreach (var group in groups)
        {
            var conditions = group.Select(filter => BuildCondition(filter, parameters));
            groupTexts.Add($"({string.Join(" AND ", conditions)})");
        }

        return string.Join(" OR ", groupTexts);
    }

    /// <summary>
    /// [Column] operator @parameter; for In a list of parameters, for IsNull and IsNotNull none.
    /// </summary>
    private static string BuildCondition(ValidatedFilter filter, List<SqlQueryParameter> parameters)
    {
        var column = SqlIdentifier.Quote(filter.Column.Name);
        var sqlOperator = FilterOperatorSql.ToSql(filter.Operator);

        if (filter.Operator is FilterOperator.IsNull or FilterOperator.IsNotNull)
        {
            return $"{column} {sqlOperator}";
        }

        // A readable column always has a type name: the validation refuses these operators on the others.
        var typeName = filter.Column.TypeName ?? throw new InvalidOperationException("A column of unknown type cannot be compared.");
        var names = filter.Values.Select(value => AddParameter(value, typeName, parameters)).ToList();

        if (filter.Operator == FilterOperator.In)
        {
            return $"{column} {sqlOperator} ({string.Join(", ", names)})";
        }

        return $"{column} {sqlOperator} {names.Single()}";
    }

    /// <summary>
    /// The requested order, then the primary key columns that are not already in it. Without the key, rows with the same value would come
    /// in any order, and with TOP the same request could even return different rows.
    /// </summary>
    private static List<string> BuildOrderBy(ValidatedQuery query)
    {
        var requested = query.OrderBy.Select(order => order.Column.Name).ToHashSet(StringComparer.Ordinal);

        var items = query.OrderBy.Select(order => $"{SqlIdentifier.Quote(order.Column.Name)} {(order.Direction == SortDirection.Desc ? "DESC" : "ASC")}");
        var tieBreakers = query.PrimaryKeyColumns.Where(name => !requested.Contains(name)).Select(name => $"{SqlIdentifier.Quote(name)} ASC");

        return [.. items, .. tieBreakers];
    }

    /// <summary>
    /// Adds the value to the parameters and returns the name to write in the SQL text.
    /// </summary>
    private static string AddParameter(object value, string typeName, List<SqlQueryParameter> parameters)
    {
        var name = $"@p{parameters.Count}";
        parameters.Add(new SqlQueryParameter(name, value, typeName));

        return name;
    }
}
