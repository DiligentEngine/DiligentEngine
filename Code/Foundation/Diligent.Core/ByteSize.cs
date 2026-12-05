using System;

namespace Diligent.Core;

/// A size in bytes, formatted for a person: "412 KB" below a megabyte (at least 1 KB, never
/// "0 KB"), then "7.2 MB" to a tenth; 1024-based. The project manager's sample sizes and the
/// import window's file sizes say sizes this way.
///
/// The Beef was a function appending to a caller's String, which is how that language writes
/// text without allocating. The C# counterpart of that pattern is a formattable value: an
/// interpolated string handler calls TryFormat straight into its buffer, so
/// `destination.TryWrite($"Downloading {new ByteSize(bytes)}", out int written)` allocates
/// nothing, and ToString is there for the places that genuinely want a string.
public readonly struct ByteSize : ISpanFormattable, IEquatable<ByteSize>
{
    private readonly ulong m_bytes;

    public ByteSize(ulong bytes)
    {
        m_bytes = bytes;
    }

    public ulong Bytes => m_bytes;

    /// The longest this can produce is a 13 digit megabyte count, a tenth and " MB", so a caller
    /// that wants a stack buffer has a size to use.
    public const int MaxFormattedLength = 24;

    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format = default,
        IFormatProvider? provider = null)
    {
        // Carried from the Beef unchanged, including the multiply: above ulong.MaxValue / 10, or
        // 1.8 exabytes, this wraps and the answer is nonsense. Left as it is because it is the
        // formula both source trees use and a file size never approaches it. Fixing it means
        // dividing before multiplying, and is a deliberate divergence if it is ever wanted.
        ulong tenths = (m_bytes * 10 + 512 * 1024) / (1024 * 1024);
        if (tenths < 10)
        {
            ulong kilobytes = Base.Max(1UL, (m_bytes + 512) / 1024);
            return destination.TryWrite(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{kilobytes} KB",
                out charsWritten);
        }

        return destination.TryWrite(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{tenths / 10}.{tenths % 10} MB",
            out charsWritten);
    }

    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        bool formatted = TryFormat(buffer, out int written, format, formatProvider);
        System.Diagnostics.Debug.Assert(formatted, "MaxFormattedLength is wrong.");
        return new string(buffer[..written]);
    }

    public override string ToString() => ToString(null, null);

    public bool Equals(ByteSize other) => m_bytes == other.m_bytes;

    public override bool Equals(object? obj) => obj is ByteSize other && Equals(other);

    public override int GetHashCode() => m_bytes.GetHashCode();

    public static bool operator ==(ByteSize a, ByteSize b) => a.Equals(b);

    public static bool operator !=(ByteSize a, ByteSize b) => !a.Equals(b);
}
