using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace SqlServerMcp.Core.Security;

/// <summary>
/// The rule for a single SQL identifier (a schema, a table or a column), shared by every name that comes from the agent.
/// It is an allow-list: only ASCII letters, digits and underscores, so a valid identifier can never carry SQL syntax.
/// </summary>
internal static partial class SqlIdentifier
{
    /// <summary>
    /// Checks that the text is a single identifier: 1 to 128 characters, starting with a letter or an underscore.
    /// </summary>
    public static bool IsValid([NotNullWhen(true)] string? identifier)
    {
        if (identifier is null)
        {
            return false;
        }
        return identifier.Length is > 0 and <= 128 && IdentifierRegex().IsMatch(identifier);
    }

    /// <summary>
    /// Returns the identifier quoted for T-SQL ([Name]). Validation already excludes ']', but escaping it anyway costs nothing
    /// and keeps this method safe on its own.
    /// </summary>
    public static string Quote(string identifier)
    {
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    // \z and not $: in .NET $ also matches before a trailing line break, so "SalesLT\n" would be a valid identifier.
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*\\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierRegex();

}
