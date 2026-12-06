using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Core;

namespace Diligent.VG.SVG;

/// One tag's attributes, and the typed reads over them.
///
/// A small owned map rather than views into the source, because a document is parsed once and the
/// values are read several times each, and a view would tie every element to the text it came
/// from.
public sealed class SVGAttributes
{
    private readonly Dictionary<string, string> m_values =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public int Count => m_values.Count;

    /// A repeated attribute takes the LAST value, matching how a browser reads one. The C#
    /// dictionary assigns over whatever was there, where the Beef had to find the string it owned
    /// and overwrite it in place.
    public void Add(ReadOnlySpan<char> name, ReadOnlySpan<char> value) =>
        m_values[name.ToString()] = value.ToString();

    public bool TryGet(ReadOnlySpan<char> name, [NotNullWhen(true)] out string? value) =>
        m_values.TryGetValue(name.ToString(), out value);

    public bool Has(ReadOnlySpan<char> name) => TryGet(name, out _);

    /// A numeric attribute, defaulting when absent or unreadable.
    ///
    /// A trailing UNIT is dropped: "12px" reads as twelve. Everything here is in user units
    /// anyway, and refusing a unit would fail on files that are otherwise fine.
    public float Number(ReadOnlySpan<char> name, float fallback = 0.0f)
    {
        if (!TryGet(name, out string? text))
        {
            return fallback;
        }

        return ParseNumber(text).ValueOr(fallback);
    }

    /// A gradient coordinate or a stop offset, which may be a PERCENTAGE.
    public float Fraction(ReadOnlySpan<char> name, float fallback)
    {
        if (!TryGet(name, out string? text))
        {
            return fallback;
        }

        return ParseFraction(text, fallback);
    }

    public bool EqualsIgnoreCase(ReadOnlySpan<char> name, ReadOnlySpan<char> expected)
    {
        if (!TryGet(name, out string? text))
        {
            return false;
        }

        return SVGScan.EqualsIgnoreCase(text, expected);
    }

    public void Clear() => m_values.Clear();

    /// The leading number of a value, ignoring any unit after it.
    public static Result<float> ParseNumber(ReadOnlySpan<char> text)
    {
        int end = 0;
        while ((end < text.Length) && (SVGScan.IsDigit(text[end]) || (text[end] == '.')
            || (text[end] == '-') || (text[end] == '+')))
        {
            end++;
        }

        if (end == 0)
        {
            return ErrorCode.InvalidArgument;
        }

        // Past what a float holds: refused, as no number.
        if (float.TryParse(text.Slice(0, end), NumberStyles.Float, CultureInfo.InvariantCulture,
            out float value) && float.IsFinite(value))
        {
            return value;
        }

        return ErrorCode.InvalidArgument;
    }

    /// A number that may carry a percent sign, which scales it into a fraction.
    public static float ParseFraction(ReadOnlySpan<char> text, float fallback)
    {
        if (!ParseNumber(text).TryGetValue(out float value))
        {
            return fallback;
        }

        ReadOnlySpan<char> trimmed = SVGScan.Trim(text);
        bool percent = !trimmed.IsEmpty && (trimmed[trimmed.Length - 1] == '%');
        return percent ? (value / 100.0f) : value;
    }
}
