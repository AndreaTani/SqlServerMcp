using System.Diagnostics.CodeAnalysis;

namespace SqlServerMcp.Core.Results;

/// <summary>
/// The outcome of an operation whose failures are expected, such as handling input from a request:
/// either a value or an error, never both and never neither.
/// Use it instead of exceptions for those failures (see the remarks on <see cref="Security.TableName.TryParse"/>).
/// </summary>
/// <typeparam name="TValue">The type of the value returned on success.</typeparam>
/// <typeparam name="TError">The expected failures: an enum, or a struct when the error carries more data. A struct keeps <see cref="Error"/> null on success.</typeparam>
/// <remarks>
/// The constructor is private: a result can only be created through <see cref="Success"/> or <see cref="Failure"/>,
/// so an invalid state (both or neither) cannot exist.
/// Check <see cref="IsSuccess"/> or <see cref="IsFailure"/> before reading <see cref="Value"/> or <see cref="Error"/>:
/// after the check the compiler knows which one is not null.
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1000:Do not declare static members on generic types",
    Justification = "Success and Failure must reach the private constructor, which is what guarantees a valid state. " +
                    "A non-generic factory class would need a wider constructor and the same type arguments, since TError cannot be inferred.")]
public sealed class Result<TValue, TError>
    where TError : struct
{
    private Result(TValue? value, TError? error)
    {
        Value = value;
        Error = error;
    }

    /// <summary>The value; <see langword="null"/> when the operation failed.</summary>
    public TValue? Value { get; }

    /// <summary>The error; <see langword="null"/> when the operation succeeded.</summary>
    public TError? Error { get; }

    /// <summary><see langword="true"/> if the operation succeeded: <see cref="Value"/> is not null.</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    /// <summary><see langword="true"/> if the operation failed: <see cref="Error"/> is not null.</summary>
    [MemberNotNullWhen(true, nameof(Error))]
    [MemberNotNullWhen(false, nameof(Value))]
    public bool IsFailure => !IsSuccess;

    /// <summary>Creates a successful result.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null. This is a bug in the calling code, not an expected failure.</exception>
    public static Result<TValue, TError> Success(TValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Result<TValue, TError>(value, error: null);
    }

    /// <summary>Creates a failed result.</summary>
    public static Result<TValue, TError> Failure(TError error) => new(value: default, error);
}