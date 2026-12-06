using System;
using System.Globalization;
using System.Text;

namespace Diligent.Json;

/// A recursive descent parser for RFC 8259 JSON, text in and a JsonValue out.
///
/// No exceptions and no partial results: a failure leaves a Null value with a message and the
/// offset. Recursion is BOUNDED, so hostile input cannot take the stack down.
///
/// The Beef parsed UTF-8 bytes; this parses UTF-16 characters, which is what a C# string is. The
/// two agree over every delimiter JSON has, and the recorded offset is a character offset rather
/// than a byte one.
public static class JsonParser
{
    /// The nesting a document may reach. Deep enough for any real document and shallow enough
    /// that the recursion cannot exhaust a thread's stack.
    public const int MaxDepth = 256;

    /// The Beef's State pointed its Error at the result's own String and wrote through it. Here
    /// the state carries the message itself and Parse copies it out, which keeps the result
    /// immutable to everything but the one method that fills it.
    private ref struct State
    {
        public ReadOnlySpan<char> Text;
        public int Position;
        public string? Error;
        public int ErrorPosition;

        public bool AtEnd => Position >= Text.Length;

        public char Peek => Position < Text.Length ? Text[Position] : '\0';

        /// Records the FIRST failure and keeps it, so the message describes the innermost problem
        /// rather than the outermost unwind. Always false, so a caller returns it.
        public bool Fail(string message, int at)
        {
            if (string.IsNullOrEmpty(Error))
            {
                Error = message;
                ErrorPosition = at;
            }

            return false;
        }

        public void SkipWhitespace()
        {
            while (Position < Text.Length)
            {
                char c = Text[Position];
                if (c is ' ' or '\t' or '\n' or '\r')
                {
                    Position++;
                }
                else
                {
                    break;
                }
            }
        }
    }

    /// Parses JSON text into outResult. On failure Ok is false, Value is Null, and Error and
    /// Position describe the first problem.
    public static void Parse(ReadOnlySpan<char> text, JsonParseResult outResult)
    {
        ArgumentNullException.ThrowIfNull(outResult);
        outResult.Clear();

        State state = default;
        state.Text = text;

        if (!ParseValue(ref state, out JsonValue? value, 0))
        {
            outResult.Error = state.Error ?? string.Empty;
            outResult.Position = state.ErrorPosition;
            return;
        }

        state.SkipWhitespace();
        if (!state.AtEnd)
        {
            // A second value after the first is not a document, and accepting it would let a
            // truncated read look like a whole one.
            outResult.Error = "trailing characters after JSON value";
            outResult.Position = state.Position;
            return;
        }

        outResult.Value = value!;
        outResult.Ok = true;
    }

    private static bool ParseValue(ref State state, out JsonValue? outValue, int depth)
    {
        outValue = null;
        if (depth > MaxDepth)
        {
            return state.Fail("maximum nesting depth exceeded", state.Position);
        }

        state.SkipWhitespace();
        if (state.AtEnd)
        {
            return state.Fail("unexpected end of input", state.Position);
        }

        char c = state.Text[state.Position];
        switch (c)
        {
            case '{':
            {
                return ParseObject(ref state, out outValue, depth);
            }

            case '[':
            {
                return ParseArray(ref state, out outValue, depth);
            }

            case '"':
            {
                state.Position++;
                StringBuilder text = new StringBuilder();
                if (!ParseString(ref state, text))
                {
                    return false;
                }

                outValue = JsonValue.MakeString(text.ToString());
                return true;
            }

            case 't':
            {
                if (Literal(ref state, "true"))
                {
                    outValue = JsonValue.MakeBool(true);
                    return true;
                }

                return state.Fail("invalid literal", state.Position);
            }

            case 'f':
            {
                if (Literal(ref state, "false"))
                {
                    outValue = JsonValue.MakeBool(false);
                    return true;
                }

                return state.Fail("invalid literal", state.Position);
            }

            case 'n':
            {
                if (Literal(ref state, "null"))
                {
                    outValue = JsonValue.MakeNull();
                    return true;
                }

                return state.Fail("invalid literal", state.Position);
            }

            default:
            {
                if (c == '-' || c is >= '0' and <= '9')
                {
                    return ParseNumber(ref state, out outValue);
                }

                return state.Fail("unexpected character", state.Position);
            }
        }
    }

    private static bool ParseArray(ref State state, out JsonValue? outValue, int depth)
    {
        state.Position++;
        JsonValue array = JsonValue.MakeArray();
        outValue = array;

        state.SkipWhitespace();
        if (state.Peek == ']')
        {
            state.Position++;
            return true;
        }

        while (true)
        {
            if (!ParseValue(ref state, out JsonValue? element, depth + 1))
            {
                return false;
            }

            array.Add(element);

            state.SkipWhitespace();
            char c = state.Peek;
            if (c == ',')
            {
                state.Position++;
                continue;
            }

            if (c == ']')
            {
                state.Position++;
                return true;
            }

            return state.Fail("expected ',' or ']' in array", state.Position);
        }
    }

    private static bool ParseObject(ref State state, out JsonValue? outValue, int depth)
    {
        state.Position++;
        JsonValue instance = JsonValue.MakeObject();
        outValue = instance;

        state.SkipWhitespace();
        if (state.Peek == '}')
        {
            state.Position++;
            return true;
        }

        while (true)
        {
            state.SkipWhitespace();
            if (state.Peek != '"')
            {
                return state.Fail("expected string key in object", state.Position);
            }

            state.Position++;

            StringBuilder key = new StringBuilder();
            if (!ParseString(ref state, key))
            {
                return false;
            }

            state.SkipWhitespace();
            if (state.Peek != ':')
            {
                return state.Fail("expected ':' after object key", state.Position);
            }

            state.Position++;

            if (!ParseValue(ref state, out JsonValue? value, depth + 1))
            {
                return false;
            }

            instance.Set(key.ToString(), value);

            state.SkipWhitespace();
            char c = state.Peek;
            if (c == ',')
            {
                state.Position++;
                continue;
            }

            if (c == '}')
            {
                state.Position++;
                return true;
            }

            return state.Fail("expected ',' or '}' in object", state.Position);
        }
    }

    /// The caller has already consumed the opening quote.
    private static bool ParseString(ref State state, StringBuilder outText)
    {
        while (state.Position < state.Text.Length)
        {
            char c = state.Text[state.Position];
            state.Position++;

            if (c == '"')
            {
                return true;
            }

            if (c == '\\')
            {
                if (state.AtEnd)
                {
                    return state.Fail("unterminated escape in string", state.Position);
                }

                char escape = state.Text[state.Position];
                state.Position++;

                switch (escape)
                {
                    case '"':
                    {
                        _ = outText.Append('"');
                        break;
                    }

                    case '\\':
                    {
                        _ = outText.Append('\\');
                        break;
                    }

                    case '/':
                    {
                        _ = outText.Append('/');
                        break;
                    }

                    case 'b':
                    {
                        _ = outText.Append('\b');
                        break;
                    }

                    case 'f':
                    {
                        _ = outText.Append('\f');
                        break;
                    }

                    case 'n':
                    {
                        _ = outText.Append('\n');
                        break;
                    }

                    case 'r':
                    {
                        _ = outText.Append('\r');
                        break;
                    }

                    case 't':
                    {
                        _ = outText.Append('\t');
                        break;
                    }

                    case 'u':
                    {
                        if (!ParseUnicodeEscape(ref state, outText))
                        {
                            return false;
                        }

                        break;
                    }

                    default:
                    {
                        return state.Fail("invalid escape character", state.Position - 1);
                    }
                }
            }
            else if (c < 0x20)
            {
                return state.Fail("control character in string (must be escaped)",
                    state.Position - 1);
            }
            else
            {
                // Anything else passes through as itself: the text is already what it should be.
                _ = outText.Append(c);
            }
        }

        return state.Fail("unterminated string", state.Position);
    }

    /// The caller has consumed the backslash and the u.
    private static bool ParseUnicodeEscape(ref State state, StringBuilder outText)
    {
        uint codepoint = 0;
        if (!ParseHex4(ref state, ref codepoint))
        {
            return false;
        }

        // A high surrogate carries only half a codepoint, so the low half must follow. C# would
        // let both halves through as two chars without complaint, which is exactly why the check
        // is kept: a lone surrogate in a document is a fault worth naming.
        if (codepoint is >= 0xD800 and <= 0xDBFF)
        {
            if (state.Position + 2 > state.Text.Length || state.Text[state.Position] != '\\'
                || state.Text[state.Position + 1] != 'u')
            {
                return state.Fail("unpaired high surrogate", state.Position);
            }

            state.Position += 2;

            uint low = 0;
            if (!ParseHex4(ref state, ref low))
            {
                return false;
            }

            if (low is < 0xDC00 or > 0xDFFF)
            {
                return state.Fail("invalid low surrogate", state.Position);
            }

            codepoint = 0x10000 + ((codepoint - 0xD800) << 10) + (low - 0xDC00);
        }
        else if (codepoint is >= 0xDC00 and <= 0xDFFF)
        {
            return state.Fail("unexpected low surrogate", state.Position);
        }

        // Beef appended a char32 and its String encoded it as UTF-8. A C# string is UTF-16, so
        // this is where a codepoint above the BMP becomes its surrogate pair again.
        _ = outText.Append(char.ConvertFromUtf32((int)codepoint));
        return true;
    }

    private static bool ParseHex4(ref State state, ref uint outValue)
    {
        if (state.Position + 4 > state.Text.Length)
        {
            return state.Fail("truncated \\u escape", state.Position);
        }

        uint value = 0;
        for (int i = 0; i < 4; i++)
        {
            char c = state.Text[state.Position];
            state.Position++;
            value <<= 4;

            if (c is >= '0' and <= '9')
            {
                value |= (uint)(c - '0');
            }
            else if (c is >= 'a' and <= 'f')
            {
                value |= (uint)(c - 'a') + 10;
            }
            else if (c is >= 'A' and <= 'F')
            {
                value |= (uint)(c - 'A') + 10;
            }
            else
            {
                return state.Fail("invalid hex digit in \\u escape", state.Position - 1);
            }
        }

        outValue = value;
        return true;
    }

    private static bool ParseNumber(ref State state, out JsonValue? outValue)
    {
        outValue = null;
        int start = state.Position;

        if (state.Peek == '-')
        {
            state.Position++;
        }

        // The integer part is one zero, or a run that does not begin with one. Scanning digits
        // loosely and letting the conversion decide would accept "01"; JSON does not, and a
        // leading zero is far more often a typo or a padded field than a number.
        int integerStart = state.Position;
        SkipDigits(ref state);
        int integerLength = state.Position - integerStart;
        if (integerLength == 0)
        {
            return state.Fail("expected a digit in number", state.Position);
        }

        if (integerLength > 1 && state.Text[integerStart] == '0')
        {
            return state.Fail("leading zero in number", integerStart);
        }

        if (state.Position < state.Text.Length && state.Text[state.Position] == '.')
        {
            state.Position++;
            SkipDigits(ref state);
        }

        if (state.Position < state.Text.Length
            && (state.Text[state.Position] == 'e' || state.Text[state.Position] == 'E'))
        {
            state.Position++;
            if (state.Position < state.Text.Length
                && (state.Text[state.Position] == '+' || state.Text[state.Position] == '-'))
            {
                state.Position++;
            }

            SkipDigits(ref state);
        }

        ReadOnlySpan<char> token = state.Text.Slice(start, state.Position - start);

        // The shape was scanned loosely above, so this is what actually rejects "-", "1e" and the
        // rest of the almost numbers. The invariant culture is named rather than assumed: JSON's
        // decimal point is a full stop wherever the machine is.
        if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture,
            out double parsed))
        {
            outValue = JsonValue.MakeNumber(parsed);
            return true;
        }

        return state.Fail("invalid number", start);
    }

    private static void SkipDigits(ref State state)
    {
        while (state.Position < state.Text.Length && state.Text[state.Position] is >= '0' and <= '9')
        {
            state.Position++;
        }
    }

    /// Consumes a keyword when it is there. Leaves the position alone when it is not.
    private static bool Literal(ref State state, ReadOnlySpan<char> word)
    {
        if (state.Position + word.Length > state.Text.Length)
        {
            return false;
        }

        if (!state.Text.Slice(state.Position, word.Length).SequenceEqual(word))
        {
            return false;
        }

        state.Position += word.Length;
        return true;
    }
}
