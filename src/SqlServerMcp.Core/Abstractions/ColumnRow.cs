namespace SqlServerMcp.Core.Abstractions;

/// <summary>
/// One column of a table, as returned by the repository. Includes positions used by Core for ordering; never returned to the agent.
/// </summary>
/// <param name="ColumnId">1-based position of the column in the table definition, used to order the columns.</param>
/// <param name="Name">Name of the column.</param>
/// <param name="TypeName">Name of the underlying system type (aliases such as dbo.Name are resolved), lower case as stored in sys.types, e.g. nvarchar. Null when the database login cannot see the type, e.g. a user-defined CLR type it has no permissions on.</param>
/// <param name="MaxLength">In bytes, as in sys.columns: 100 for NVARCHAR(50), -1 for (MAX).</param>
/// <param name="Precision">Only for numeric types.</param>
/// <param name="Scale">Only for numeric types.</param>
/// <param name="IsNullable">Indicates if the column allows NULL values.</param>
/// <param name="Description">The MS_Description extended property; null if not set.</param>
public sealed record ColumnRow(
    int ColumnId, 
    string Name, 
    string? TypeName, 
    short MaxLength, 
    byte Precision, 
    byte Scale, 
    bool IsNullable, 
    string? Description);
