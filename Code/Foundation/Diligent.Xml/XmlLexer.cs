using System;
using System.Text;

namespace Diligent.Xml;

/// The scanning primitives the parser is built from.
///
/// Every one of these takes a view and reports how much it consumed, so the parser holds the
/// position and the lexer holds no state at all.
///
/// The Beef scanned UTF-8 BYTES, since a Beef String is UTF-8; this scans UTF-16 characters,
/// since a C# string is. The rules read the same because they are written as predicates rather
/// than as byte tables: everything above ASCII is accepted wholesale either way, being part of a
/// character this scan does not decode. What differs is the unit a reported length is in, which
/// the parser then reports as a position.
public static class XmlLexer
{
    /// XML whitespace, which is these four characters and nothing else. Notably not the same set
    /// as a general "is space" test.
    public static bool IsWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n';

    public static int GetWhitespaceLength(ReadOnlySpan<char> text)
    {
        int index = 0;
        while (index < text.Length && IsWhitespace(text[index]))
        {
            index++;
        }

        return index;
    }

    /// What a name may START with: a letter, an underscore, or a colon, plus everything above
    /// ASCII.
    ///
    /// A predicate rather than a lookup table: it says the rule rather than encoding it, and a
    /// test walks the values to prove the two agree. Characters above 0x7F are accepted wholesale
    /// because they belong to a character this scan does not decode, and the alternative is
    /// rejecting every non-ASCII name.
    public static bool IsNameStartChar(char c) =>
        c == ':' || c == '_' || c is >= 'A' and <= 'Z' || c is >= 'a' and <= 'z' || c >= 0x80;

    /// What a name may CONTINUE with: the above, plus digits, hyphen and dot.
    public static bool IsNameChar(char c) =>
        IsNameStartChar(c) || c is >= '0' and <= '9' || c == '-' || c == '.';

    public static bool IsHexDigit(char c) =>
        c is >= '0' and <= '9' || c is >= 'A' and <= 'F' || c is >= 'a' and <= 'f';

    /// The value of a hex digit, or -1 when it is not one.
    public static int HexDigitValue(char c)
    {
        if (c is >= '0' and <= '9')
        {
            return c - '0';
        }

        if (c is >= 'A' and <= 'F')
        {
            return c - 'A' + 10;
        }

        if (c is >= 'a' and <= 'f')
        {
            return c - 'a' + 10;
        }

        return -1;
    }

    /// XML 1.0's valid character ranges. The gaps are the surrogate range and the two
    /// noncharacters at the end of the BMP, which are not permitted even by reference.
    public static bool IsValidXmlChar(uint code) =>
        code == 0x09 || code == 0x0A || code == 0x0D
            || code is >= 0x20 and <= 0xD7FF
            || code is >= 0xE000 and <= 0xFFFD
            || code is >= 0x10000 and <= 0x10FFFF;

    public static bool IsValidName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || !IsNameStartChar(name[0]))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            if (!IsNameChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// Splits "prefix:local". With no colon the whole thing is the local name and the prefix is
    /// empty, which is what an unprefixed name means.
    public static void SplitQualifiedName(ReadOnlySpan<char> qualifiedName, out string prefix,
        out string localName)
    {
        int colon = qualifiedName.IndexOf(':');
        if (colon < 0)
        {
            prefix = string.Empty;
            localName = qualifiedName.ToString();
            return;
        }

        prefix = qualifiedName[..colon].ToString();
        localName = qualifiedName[(colon + 1)..].ToString();
    }

    // ---- readers ----

    /// Reads a name: one start character then any number of name characters.
    public static XmlResult ReadName(ReadOnlySpan<char> text, out int length)
    {
        length = 0;
        if (text.IsEmpty || !IsNameStartChar(text[0]))
        {
            return XmlResult.NameEmpty;
        }

        int index = 1;
        while (index < text.Length && IsNameChar(text[index]))
        {
            index++;
        }

        length = index;
        return XmlResult.Ok;
    }

    public static XmlResult ReadName(ReadOnlySpan<char> text, out int length, out string output)
    {
        XmlResult result = ReadName(text, out length);
        output = result == XmlResult.Ok ? text[..length].ToString() : string.Empty;
        return result;
    }

    /// Reads a quoted attribute value, decoding references as it goes. The length covers both
    /// quotes; the output holds the decoded value.
    public static XmlResult ReadAttributeValue(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        length = 0;
        _ = output.Clear();

        if (text.IsEmpty)
        {
            return XmlResult.AttributeMissingQuote;
        }

        char quote = text[0];
        if (quote != '"' && quote != '\'')
        {
            return XmlResult.AttributeMissingQuote;
        }

        int index = 1;
        while (index < text.Length)
        {
            char c = text[index];
            if (c == quote)
            {
                length = index + 1;
                return XmlResult.Ok;
            }

            // A raw '<' in an attribute value is always an error: it would be markup.
            if (c == '<')
            {
                return XmlResult.AttributeValueInvalid;
            }

            if (c == '&')
            {
                XmlResult result = DecodeReference(text[index..], out int referenceLength, output);
                if (result != XmlResult.Ok)
                {
                    return result;
                }

                index += referenceLength;
                continue;
            }

            _ = output.Append(c);
            index++;
        }

        return XmlResult.AttributeMissingQuote;
    }

    /// Reads text content up to any of the stop characters, decoding references.
    public static XmlResult ReadTextContent(ReadOnlySpan<char> text, out int length,
        StringBuilder output, ReadOnlySpan<char> stopChars = default)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (stopChars.IsEmpty)
        {
            stopChars = "<";
        }

        length = 0;
        _ = output.Clear();

        int index = 0;
        while (index < text.Length)
        {
            char c = text[index];
            if (stopChars.IndexOf(c) >= 0)
            {
                break;
            }

            if (c == '&')
            {
                XmlResult result = DecodeReference(text[index..], out int referenceLength, output);
                if (result != XmlResult.Ok)
                {
                    return result;
                }

                index += referenceLength;
                continue;
            }

            _ = output.Append(c);
            index++;
        }

        length = index;
        return XmlResult.Ok;
    }

    /// Decodes one reference, which the text must start with.
    public static XmlResult DecodeReference(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        length = 0;
        if (text.IsEmpty || text[0] != '&')
        {
            return XmlResult.EntityMalformed;
        }

        if (text.Length > 2 && text[1] == '#')
        {
            return DecodeCharacterReference(text, out length, output);
        }

        return DecodeEntityReference(text, out length, output);
    }

    /// Reads a CDATA body, given the text AFTER the opening, consuming through "]]&gt;".
    public static XmlResult ReadCDataContent(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        length = 0;
        _ = output.Clear();

        int index = 0;
        while (index < text.Length)
        {
            if (index + 2 < text.Length && text[index] == ']' && text[index + 1] == ']'
                && text[index + 2] == '>')
            {
                length = index + 3;
                return XmlResult.Ok;
            }

            _ = output.Append(text[index]);
            index++;
        }

        return XmlResult.CDataUnclosed;
    }

    /// Reads a comment body, given the text AFTER the opening, consuming through "--&gt;".
    ///
    /// A "--" that is not the close is an error rather than content: XML forbids it inside a
    /// comment outright.
    public static XmlResult ReadCommentContent(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        length = 0;
        _ = output.Clear();

        int index = 0;
        while (index < text.Length)
        {
            if (index + 2 < text.Length && text[index] == '-' && text[index + 1] == '-')
            {
                if (text[index + 2] == '>')
                {
                    length = index + 3;
                    return XmlResult.Ok;
                }

                return XmlResult.CommentIllegalSequence;
            }

            _ = output.Append(text[index]);
            index++;
        }

        return XmlResult.CommentUnclosed;
    }

    /// Reads a processing instruction, given the text AFTER the "&lt;?", through "?&gt;".
    public static XmlResult ReadProcessingInstruction(ReadOnlySpan<char> text, out int length,
        out string target, StringBuilder data)
    {
        ArgumentNullException.ThrowIfNull(data);

        length = 0;
        _ = data.Clear();

        if (ReadName(text, out int nameLength, out target) != XmlResult.Ok)
        {
            return XmlResult.PIInvalid;
        }

        int index = nameLength;
        while (index < text.Length && IsWhitespace(text[index]))
        {
            index++;
        }

        // A target with no data at all.
        if (index + 1 < text.Length && text[index] == '?' && text[index + 1] == '>')
        {
            length = index + 2;
            return XmlResult.Ok;
        }

        while (index < text.Length)
        {
            if (index + 1 < text.Length && text[index] == '?' && text[index + 1] == '>')
            {
                length = index + 2;
                return XmlResult.Ok;
            }

            _ = data.Append(text[index]);
            index++;
        }

        return XmlResult.PIUnclosed;
    }

    // ---- internals ----

    /// A numeric character reference, decimal or hexadecimal.
    ///
    /// The overflow guard is on the accumulator rather than after it: a long enough run of digits
    /// would wrap around into a value that looks legitimate.
    private static XmlResult DecodeCharacterReference(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        length = 0;
        if (text.Length < 4 || text[0] != '&' || text[1] != '#')
        {
            return XmlResult.CharRefInvalid;
        }

        int index = 2;
        bool isHex = false;
        if (text[index] == 'x' || text[index] == 'X')
        {
            isHex = true;
            index++;
        }

        if (index >= text.Length)
        {
            return XmlResult.CharRefInvalid;
        }

        uint codepoint = 0;
        bool hasDigits = false;
        while (index < text.Length)
        {
            char c = text[index];
            if (c == ';')
            {
                if (!hasDigits)
                {
                    return XmlResult.CharRefInvalid;
                }

                if (codepoint == 0 || codepoint > 0x10FFFF)
                {
                    return XmlResult.CharRefOutOfRange;
                }

                if (!IsValidXmlChar(codepoint))
                {
                    return XmlResult.CharRefOutOfRange;
                }

                // Beef appended a char32 into a UTF-8 String; a C# string is UTF-16, so this is
                // where a codepoint above the BMP becomes its surrogate pair.
                _ = output.Append(char.ConvertFromUtf32((int)codepoint));
                length = index + 1;
                return XmlResult.Ok;
            }

            if (isHex)
            {
                if (!IsHexDigit(c))
                {
                    return XmlResult.CharRefInvalid;
                }

                uint digit = (uint)HexDigitValue(c);
                if (codepoint > (0x10FFFF - digit) / 16)
                {
                    return XmlResult.CharRefOutOfRange;
                }

                codepoint = (codepoint * 16) + digit;
            }
            else
            {
                if (c is < '0' or > '9')
                {
                    return XmlResult.CharRefInvalid;
                }

                uint digit = (uint)(c - '0');
                if (codepoint > (0x10FFFF - digit) / 10)
                {
                    return XmlResult.CharRefOutOfRange;
                }

                codepoint = (codepoint * 10) + digit;
            }

            hasDigits = true;
            index++;
        }

        return XmlResult.CharRefInvalid;
    }

    /// A named reference. Only the five the specification predefines are known: anything else
    /// would need a document type declaration, which this parser does not read.
    private static XmlResult DecodeEntityReference(ReadOnlySpan<char> text, out int length,
        StringBuilder output)
    {
        length = 0;
        if (text.IsEmpty || text[0] != '&')
        {
            return XmlResult.EntityMalformed;
        }

        int index = 1;
        int nameStart = index;
        while (index < text.Length && text[index] != ';')
        {
            char c = text[index];
            if (index == nameStart)
            {
                if (!IsNameStartChar(c))
                {
                    return XmlResult.EntityMalformed;
                }
            }
            else if (!IsNameChar(c))
            {
                return XmlResult.EntityMalformed;
            }

            index++;
        }

        if (index >= text.Length || text[index] != ';')
        {
            return XmlResult.EntityMalformed;
        }

        ReadOnlySpan<char> name = text[nameStart..index];
        length = index + 1;

        if (name.SequenceEqual("amp"))
        {
            _ = output.Append('&');
        }
        else if (name.SequenceEqual("lt"))
        {
            _ = output.Append('<');
        }
        else if (name.SequenceEqual("gt"))
        {
            _ = output.Append('>');
        }
        else if (name.SequenceEqual("apos"))
        {
            _ = output.Append('\'');
        }
        else if (name.SequenceEqual("quot"))
        {
            _ = output.Append('"');
        }
        else
        {
            return XmlResult.EntityUnknown;
        }

        return XmlResult.Ok;
    }
}
