using System;

namespace Diligent.Core;

/// A string's identity as a hash, without the string.
///
/// For names that are compared and keyed on but never shown: a channel name, a parameter name,
/// an event name. Cheap to store, cheap to compare, and it makes the name a value rather than an
/// allocation.
///
/// The TEXT IS NOT KEPT. This is an identity, not a name, and it cannot be turned back into one.
/// Anything a person will read has to keep the string as well.
[NoAlloc]
public readonly struct StringHash : IEquatable<StringHash>
{
    private readonly ulong m_value;

    /// Zero means NO VALUE, which is why a default constructed one is not a valid identity: it is
    /// the one hash a real string is assumed never to produce.
    public StringHash(ReadOnlySpan<char> text)
    {
        m_value = Hashing.HashText(text);
    }

    public ulong Value => m_value;

    public bool IsValid => m_value != 0;

    public bool Equals(StringHash other) => m_value == other.m_value;

    public override bool Equals(object? obj) => obj is StringHash other && Equals(other);

    /// Finalised rather than used raw: FNV's low bits are not well distributed, and a dictionary
    /// takes the low bits.
    public override int GetHashCode() => (int)Hashing.HashInteger(m_value);

    public static bool operator ==(StringHash a, StringHash b) => a.Equals(b);

    public static bool operator !=(StringHash a, StringHash b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() => $"StringHash({m_value:X16})";
}
