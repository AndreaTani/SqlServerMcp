using System.Diagnostics.CodeAnalysis;

namespace SqlServerMcp.Core.Results;

/// <summary>
/// Why a query_table request failed: either the table cannot be used, or the request has validation errors. Never both:
/// without the table there are no columns to check the request against.
/// </summary>
/// <remarks>
/// Check <see cref="IsTableError"/> before reading <see cref="TableError"/> or <see cref="ValidationErrors"/>:
/// the compiler reports a caller that forgets one of the two cases.
/// </remarks>
public readonly record struct QueryTableError
{
    private QueryTableError(TableLookupError? tableError, IReadOnlyList<QueryValidationError>? validationErrors)
    {
        TableError = tableError;
        ValidationErrors = validationErrors;
    }

    /// <summary>The problem with the table; <see langword="null"/> when the request has validation errors.</summary>
    public TableLookupError? TableError { get; }

    /// <summary>The validation errors, in the order of the request; <see langword="null"/> when the problem is the table.</summary>
    public IReadOnlyList<QueryValidationError>? ValidationErrors { get; }

    /// <summary><see langword="true"/> if the problem is the table; <see langword="false"/> if it is the rest of the request.</summary>
    [MemberNotNullWhen(true, nameof(TableError))]
    [MemberNotNullWhen(false, nameof(ValidationErrors))]
    public bool IsTableError => ValidationErrors is null;

    /// <summary>Creates the error for a table that cannot be used.</summary>
    public static QueryTableError ForTable(TableLookupError error)
    {
        return new QueryTableError(error, validationErrors: null);
    }

    /// <summary>Creates the error for a request that is not valid.</summary>
    public static QueryTableError ForRequest(IReadOnlyList<QueryValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new QueryTableError(tableError: null, errors);
    }
}
