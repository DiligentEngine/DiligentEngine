using System;
using System.Globalization;
using System.Text;

namespace Diligent.Json;

/// Writes a value as JSON text: compact, or indented two spaces per level.
internal static class JsonWriter
{
    private const string HexDigits = "0123456789abcdef";

    /// Appends the JSON text for a value.
    public static void Write(JsonValue? value, StringBuilder outText, bool pretty = false) =>
        WriteValue(value, outText, pretty, 0);

    private static void WriteValue(JsonValue? value, StringBuilder outText, bool pretty,
        int depth)
    {
        if (value is null)
        {
            _ = outText.Append("null");
            return;
        }

        switch (value.Type)
        {
            case JsonType.Null:
            {
                _ = outText.Append("null");
                break;
            }

            case JsonType.Bool:
            {
                _ = outText.Append(value.AsBool() ? "true" : "false");
                break;
            }

            case JsonType.Number:
            {
                WriteNumber(value.AsNumber(), outText);
                break;
            }

            case JsonType.String:
            {
                WriteEscaped(value.AsString(), outText);
                break;
            }

            case JsonType.Array:
            {
                int count = value.Count;
                if (count == 0)
                {
                    _ = outText.Append("[]");
                    return;
                }

                _ = outText.Append('[');
                for (int i = 0; i < count; i++)
                {
                    if (i != 0)
                    {
                        _ = outText.Append(',');
                    }

                    if (pretty)
                    {
                        WriteIndent(outText, depth + 1);
                    }

                    WriteValue(value.At(i), outText, pretty, depth + 1);
                }

                if (pretty)
                {
                    WriteIndent(outText, depth);
                }

                _ = outText.Append(']');
                break;
            }

            case JsonType.Object:
            {
                ReadOnlySpan<string> keys = value.Keys;
                if (keys.Length == 0)
                {
                    _ = outText.Append("{}");
                    return;
                }

                _ = outText.Append('{');
                for (int i = 0; i < keys.Length; i++)
                {
                    if (i != 0)
                    {
                        _ = outText.Append(',');
                    }

                    if (pretty)
                    {
                        WriteIndent(outText, depth + 1);
                    }

                    WriteEscaped(keys[i], outText);
                    _ = outText.Append(pretty ? ": " : ":");
                    WriteValue(value.Get(keys[i]), outText, pretty, depth + 1);
                }

                if (pretty)
                {
                    WriteIndent(outText, depth);
                }

                _ = outText.Append('}');
                break;
            }

            default:
            {
                _ = outText.Append("null");
                break;
            }
        }
    }

    private static void WriteIndent(StringBuilder outText, int depth)
    {
        _ = outText.Append('\n');
        for (int i = 0; i < depth; i++)
        {
            _ = outText.Append("  ");
        }
    }

    /// A number JSON can hold. NaN and the infinities cannot be written at all, so they degrade
    /// to null and the output stays parseable.
    private static void WriteNumber(double value, StringBuilder outText)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            _ = outText.Append("null");
            return;
        }

        // A whole number prints without a decimal point, which is what makes an integer field
        // round trip as it was written rather than gaining a ".0". Bounded, because outside that
        // range the conversion to an integer is not defined and every such double is a whole
        // number anyway.
        if (value is >= -1.0e15 and <= 1.0e15 && value == (long)value)
        {
            _ = outText.Append(((long)value).ToString(CultureInfo.InvariantCulture));
            return;
        }

        // The invariant culture, spelled out: a comma for the decimal point would be a different
        // document, and the shortest round-trippable form is the framework's default here.
        _ = outText.Append(value.ToString(CultureInfo.InvariantCulture));
    }

    /// The escapes RFC 8259 requires, and no more: text that is already valid passes through as
    /// itself rather than being expanded into escapes.
    private static void WriteEscaped(ReadOnlySpan<char> text, StringBuilder outText)
    {
        _ = outText.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '"':
                {
                    _ = outText.Append("\\\"");
                    break;
                }

                case '\\':
                {
                    _ = outText.Append("\\\\");
                    break;
                }

                case '\b':
                {
                    _ = outText.Append("\\b");
                    break;
                }

                case '\f':
                {
                    _ = outText.Append("\\f");
                    break;
                }

                case '\n':
                {
                    _ = outText.Append("\\n");
                    break;
                }

                case '\r':
                {
                    _ = outText.Append("\\r");
                    break;
                }

                case '\t':
                {
                    _ = outText.Append("\\t");
                    break;
                }

                default:
                {
                    if (c < 0x20)
                    {
                        // Every other control character, which JSON forbids raw.
                        _ = outText.Append("\\u00");
                        _ = outText.Append(HexDigits[(c >> 4) & 0xF]);
                        _ = outText.Append(HexDigits[c & 0xF]);
                    }
                    else
                    {
                        _ = outText.Append(c);
                    }

                    break;
                }
            }
        }

        _ = outText.Append('"');
    }
}
