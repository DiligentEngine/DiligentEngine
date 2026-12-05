using System;

namespace Diligent.Core;

/// An operation that either succeeded or failed with an <see cref="ErrorCode"/>.
///
/// C# has no Result type, and the engine's two source trees both put failure in the signature
/// rather than in an exception, so this is the type that carries that over. It is a value: no
/// allocation, which is what rules out exceptions on the frame path, and nothing to dispose.
///
/// Beef had two shapes, Result&lt;void&gt; for a bare success-or-failure and
/// Result&lt;void, ErrorCode&gt; for one that says why. Both land here, with
/// <see cref="ErrorCode.Unknown"/> standing in where the Beef gave no reason.
///
/// Unlike Beef, the compiler will NOT warn when a returned Result is dropped. That is what the
/// analyzer is for; until it exists, read the call site.
[NoAlloc]
public readonly struct Result : IEquatable<Result>
{
    private readonly ErrorCode m_error;
    private readonly bool m_isOk;

    private Result(bool isOk, ErrorCode error)
    {
        m_isOk = isOk;
        m_error = error;
    }

    /// It worked.
    public static Result Ok => new Result(true, ErrorCode.Unknown);

    /// It did not, for this reason.
    public static Result Fail(ErrorCode error) => new Result(false, error);

    public bool IsOk => m_isOk;
    public bool IsError => !m_isOk;

    /// Why it failed, or <see cref="ErrorCode.Unknown"/> when it did not fail at all. Test
    /// <see cref="IsOk"/> first; this is not a discriminator.
    public ErrorCode Error => m_error;

    /// The shape a caller that handles the failure wants:
    /// `if (Thing().TryGetError(out var error)) { ... }`.
    public bool TryGetError(out ErrorCode error)
    {
        error = m_error;
        return !m_isOk;
    }

    /// So a failing method body reads `return ErrorCode.NotFound;`, which is as close as C# gets
    /// to what the Beef said.
    public static implicit operator Result(ErrorCode error) => Fail(error);

    public bool Equals(Result other) => m_isOk == other.m_isOk && m_error == other.m_error;
    public override bool Equals(object? obj) => obj is Result other && Equals(other);
    public override int GetHashCode() => System.HashCode.Combine(m_isOk, m_error);
    public static bool operator ==(Result a, Result b) => a.Equals(b);
    public static bool operator !=(Result a, Result b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() => m_isOk ? "Ok" : $"Error({m_error})";
}

/// An operation that either produced a value or failed with an <see cref="ErrorCode"/>.
///
/// See <see cref="Result"/> for why this exists and what it does not do.
public readonly struct Result<T>
{
    private readonly T m_value;
    private readonly ErrorCode m_error;
    private readonly bool m_isOk;

    private Result(bool isOk, T value, ErrorCode error)
    {
        m_isOk = isOk;
        m_value = value;
        m_error = error;
    }

    public static Result<T> Ok(T value) => new Result<T>(true, value, ErrorCode.Unknown);
    public static Result<T> Fail(ErrorCode error) => new Result<T>(false, default!, error);

    public bool IsOk => m_isOk;
    public bool IsError => !m_isOk;

    /// The value. Reading it on a failed Result is a defect in the caller, not a condition to
    /// handle, so it throws rather than handing back a default that would travel.
    public T Value => m_isOk
        ? m_value
        : throw new InvalidOperationException($"Result<{typeof(T).Name}> failed with {m_error}.");

    public ErrorCode Error => m_error;

    /// The shape most call sites want, and the one that cannot be read wrong.
    public bool TryGetValue(out T value)
    {
        value = m_value;
        return m_isOk;
    }

    public bool TryGetError(out ErrorCode error)
    {
        error = m_error;
        return !m_isOk;
    }

    /// The value if it worked, this instead if it did not. For the 169 places the Beef said
    /// GetValueOrDefault.
    public T ValueOr(T fallback) => m_isOk ? m_value : fallback;

    /// So a method body reads `return texture;` and `return ErrorCode.NotFound;`.
    public static implicit operator Result<T>(T value) => Ok(value);
    public static implicit operator Result<T>(ErrorCode error) => Fail(error);

    /// Drops the value, keeping only whether it worked and why not.
    public Result AsStatus() => m_isOk ? Result.Ok : Result.Fail(m_error);

    public override string ToString() => m_isOk ? $"Ok({m_value})" : $"Error({m_error})";
}
