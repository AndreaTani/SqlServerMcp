namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// One parameter of a <see cref="SqlQuery"/>.
/// </summary>
/// <param name="Name">The name as written in the SQL text, e.g. "@p0".</param>
/// <param name="Value">The value, already in the .NET type that matches the column.</param>
/// <param name="TypeName">The type of the column, lower case as stored in sys.types. The parameter must have the same type: with a different one SQL Server could convert the column instead, and could not use its index.</param>
public sealed record SqlQueryParameter(string Name, object Value, string TypeName);
