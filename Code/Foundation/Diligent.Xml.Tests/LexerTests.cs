using System.Text;
using Xunit;

namespace Diligent.Xml.Tests;

/// The scanning primitives: whitespace, names, values, references and the bodies of the
/// constructs that have an explicit close.
public class LexerTests
{
    [Fact]
    public void WhitespaceLength()
    {
        Assert.Equal(3, XmlLexer.GetWhitespaceLength("   abc"));
        Assert.Equal(4, XmlLexer.GetWhitespaceLength(" \t\r\nabc"));
        Assert.Equal(0, XmlLexer.GetWhitespaceLength("abc"));
        Assert.Equal(0, XmlLexer.GetWhitespaceLength(""));
        Assert.Equal(3, XmlLexer.GetWhitespaceLength("   "));
    }

    /// XML whitespace is exactly four characters, which is not the same as a general is-space
    /// test: a vertical tab or a form feed is not whitespace here.
    [Fact]
    public void IsWhitespace()
    {
        Assert.True(XmlLexer.IsWhitespace(' '));
        Assert.True(XmlLexer.IsWhitespace('\t'));
        Assert.True(XmlLexer.IsWhitespace('\r'));
        Assert.True(XmlLexer.IsWhitespace('\n'));
        Assert.False(XmlLexer.IsWhitespace('a'));
        Assert.False(XmlLexer.IsWhitespace('\v'));
        Assert.False(XmlLexer.IsWhitespace('\f'));
        Assert.False(XmlLexer.IsWhitespace('\0'));
    }

    /// The predicates stand in for lookup tables, so they have to agree with the rule over every
    /// value of the unit they take. The Beef walked all 256 byte values; a C# char is 16 bits, so
    /// this walks all 65,536 of them, the non-ASCII ones included.
    [Fact]
    public void NameCharacterClassesCoverEveryCharacter()
    {
        for (int value = 0; value < 0x10000; value++)
        {
            char c = (char)value;
            bool isLetter = c is >= 'A' and <= 'Z' || c is >= 'a' and <= 'z';
            bool isDigit = c is >= '0' and <= '9';
            bool isHigh = value >= 0x80;

            bool expectedStart = isLetter || c == ':' || c == '_' || isHigh;
            bool expectedChar = expectedStart || isDigit || c == '-' || c == '.';

            Assert.Equal(expectedStart, XmlLexer.IsNameStartChar(c));
            Assert.Equal(expectedChar, XmlLexer.IsNameChar(c));
        }
    }

    [Fact]
    public void ReadName()
    {
        Assert.Equal(XmlResult.Ok, XmlLexer.ReadName("element>", out int length));
        Assert.Equal(7, length);

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadName("ns:local ", out length));
        Assert.Equal(8, length); // a colon is a name character

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadName("a1-2.3_x=", out length));
        Assert.Equal(8, length);

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadName("_under", out length));
        Assert.Equal(6, length);
    }

    [Fact]
    public void ReadNameRejectsWhatCannotStartOne()
    {
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName("", out int length));
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName("1abc", out length));
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName("-abc", out length));
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName(".abc", out length));
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName(" abc", out length));
        Assert.Equal(0, length); // nothing was consumed
    }

    [Fact]
    public void ReadNameWithOutput()
    {
        Assert.Equal(XmlResult.Ok, XmlLexer.ReadName("tag attr=\"x\"", out int length,
            out string name));
        Assert.Equal("tag", name);
        Assert.Equal(3, length);

        // The Beef left the caller's string untouched on a failure; an out parameter cannot, so
        // this reads empty rather than keeping what was there.
        Assert.Equal(XmlResult.NameEmpty, XmlLexer.ReadName("1bad", out length, out name));
        Assert.Equal(string.Empty, name);
    }

    [Fact]
    public void ReadAttributeValueTakesEitherQuote()
    {
        StringBuilder value = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"hello\" rest", out int length,
            value));
        Assert.Equal("hello", value.ToString());
        Assert.Equal(7, length); // both quotes are consumed

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("'world'", out length, value));
        Assert.Equal("world", value.ToString());

        // The other quote is ordinary data inside a value.
        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"it's\"", out length, value));
        Assert.Equal("it's", value.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"\"", out length, value));
        Assert.Equal(string.Empty, value.ToString());
    }

    [Fact]
    public void ReadAttributeValueDecodesReferences()
    {
        StringBuilder value = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"a &amp; b\"", out int length,
            value));
        Assert.Equal("a & b", value.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"&lt;tag&gt;\"", out length,
            value));
        Assert.Equal("<tag>", value.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue(
            "\"&quot;q&quot; &apos;a&apos;\"", out length, value));
        Assert.Equal("\"q\" 'a'", value.ToString());

        // Decimal and hexadecimal.
        Assert.Equal(XmlResult.Ok, XmlLexer.ReadAttributeValue("\"&#65;&#x42;\"", out length,
            value));
        Assert.Equal("AB", value.ToString());
    }

    [Fact]
    public void ReadAttributeValueErrors()
    {
        StringBuilder value = new StringBuilder();

        Assert.Equal(XmlResult.AttributeMissingQuote, XmlLexer.ReadAttributeValue("",
            out int length, value));
        Assert.Equal(XmlResult.AttributeMissingQuote, XmlLexer.ReadAttributeValue("bare",
            out length, value));
        Assert.Equal(XmlResult.AttributeMissingQuote, XmlLexer.ReadAttributeValue("\"unclosed",
            out length, value));

        // A raw '<' would be markup, so it is never data.
        Assert.Equal(XmlResult.AttributeValueInvalid, XmlLexer.ReadAttributeValue("\"a < b\"",
            out length, value));
    }

    [Fact]
    public void ReadTextContent()
    {
        StringBuilder text = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadTextContent("hello<tag>", out int length, text));
        Assert.Equal("hello", text.ToString());
        Assert.Equal(5, length); // the stop character is left for the caller

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadTextContent("a &amp; b<", out length, text));
        Assert.Equal("a & b", text.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadTextContent("no markup at all", out length,
            text));
        Assert.Equal("no markup at all", text.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadTextContent("<immediate", out length, text));
        Assert.Equal(string.Empty, text.ToString());
        Assert.Equal(0, length);
    }

    [Fact]
    public void ReadCDataContent()
    {
        StringBuilder data = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadCDataContent("raw <b>markup</b>]]>after",
            out int length, data));
        Assert.Equal("raw <b>markup</b>", data.ToString()); // nothing inside is interpreted
        Assert.Equal(20, length);

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadCDataContent("]]>", out length, data));
        Assert.Equal(string.Empty, data.ToString());

        Assert.Equal(XmlResult.CDataUnclosed, XmlLexer.ReadCDataContent("never closed",
            out length, data));
    }

    [Fact]
    public void ReadCommentContent()
    {
        StringBuilder text = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadCommentContent(" a comment -->rest",
            out int length, text));
        Assert.Equal(" a comment ", text.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadCommentContent("-->", out length, text));
        Assert.Equal(string.Empty, text.ToString());

        Assert.Equal(XmlResult.CommentUnclosed, XmlLexer.ReadCommentContent("never closed",
            out length, text));

        // XML forbids "--" inside a comment outright, so it is an error rather than data.
        Assert.Equal(XmlResult.CommentIllegalSequence, XmlLexer.ReadCommentContent("a -- b -->",
            out length, text));
    }

    [Fact]
    public void ReadProcessingInstruction()
    {
        StringBuilder data = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadProcessingInstruction("php echo 1; ?>rest",
            out int length, out string target, data));
        Assert.Equal("php", target);
        Assert.Equal("echo 1; ", data.ToString());

        Assert.Equal(XmlResult.Ok, XmlLexer.ReadProcessingInstruction("target?>", out length,
            out target, data));
        Assert.Equal("target", target);
        Assert.Equal(string.Empty, data.ToString()); // a target with no data

        Assert.Equal(XmlResult.PIUnclosed, XmlLexer.ReadProcessingInstruction("unclosed data",
            out length, out target, data));
        Assert.Equal(XmlResult.PIInvalid, XmlLexer.ReadProcessingInstruction("1bad?>", out length,
            out target, data));
    }

    [Fact]
    public void IsValidName()
    {
        Assert.True(XmlLexer.IsValidName("element"));
        Assert.True(XmlLexer.IsValidName("ns:local"));
        Assert.True(XmlLexer.IsValidName("_x"));
        Assert.True(XmlLexer.IsValidName("a1-2.3"));

        Assert.False(XmlLexer.IsValidName(""));
        Assert.False(XmlLexer.IsValidName("1abc"));
        Assert.False(XmlLexer.IsValidName("a b"));
        Assert.False(XmlLexer.IsValidName("a<b"));
    }

    [Fact]
    public void SplitQualifiedName()
    {
        XmlLexer.SplitQualifiedName("ns:local", out string prefix, out string localName);
        Assert.Equal("ns", prefix);
        Assert.Equal("local", localName);

        // No colon means the whole thing is local and the prefix is empty, which is what an
        // unprefixed name means.
        XmlLexer.SplitQualifiedName("bare", out prefix, out localName);
        Assert.Equal(string.Empty, prefix);
        Assert.Equal("bare", localName);

        // The FIRST colon splits.
        XmlLexer.SplitQualifiedName("a:b:c", out prefix, out localName);
        Assert.Equal("a", prefix);
        Assert.Equal("b:c", localName);

        XmlLexer.SplitQualifiedName("", out prefix, out localName);
        Assert.Equal(string.Empty, prefix);
        Assert.Equal(string.Empty, localName);
    }

    [Fact]
    public void ReferenceErrors()
    {
        StringBuilder output = new StringBuilder();

        Assert.Equal(XmlResult.EntityUnknown, XmlLexer.DecodeReference("&unknown;",
            out int length, output));

        // No semicolon.
        Assert.Equal(XmlResult.EntityMalformed, XmlLexer.DecodeReference("&amp", out length,
            output));

        // An EMPTY name reads as unknown rather than malformed: the loop that validates each name
        // character never runs, so nothing rejects the absence of one. This pins what the lexer
        // does rather than what it arguably should.
        Assert.Equal(XmlResult.EntityUnknown, XmlLexer.DecodeReference("&;", out length, output));
        Assert.Equal(XmlResult.EntityMalformed, XmlLexer.DecodeReference("nothing", out length,
            output));

        Assert.Equal(XmlResult.CharRefInvalid, XmlLexer.DecodeReference("&#xZZ;", out length,
            output));
        Assert.Equal(XmlResult.CharRefInvalid, XmlLexer.DecodeReference("&#;", out length,
            output));

        // Zero is not a character, and the range stops at 0x10FFFF.
        Assert.Equal(XmlResult.CharRefOutOfRange, XmlLexer.DecodeReference("&#0;", out length,
            output));
        Assert.Equal(XmlResult.CharRefOutOfRange, XmlLexer.DecodeReference("&#x110000;",
            out length, output));
    }

    /// The valid ranges have gaps, and a reference to something in one of them is an error rather
    /// than a character nobody can render.
    [Fact]
    public void CharacterReferencesRespectTheValidRanges()
    {
        StringBuilder output = new StringBuilder();

        // The surrogate range is not a character.
        Assert.Equal(XmlResult.CharRefOutOfRange, XmlLexer.DecodeReference("&#xD800;",
            out int length, output));

        // Nor are the two noncharacters at the end of the plane.
        Assert.Equal(XmlResult.CharRefOutOfRange, XmlLexer.DecodeReference("&#xFFFE;",
            out length, output));

        // Most control characters are excluded, but tab, newline and return are not.
        Assert.Equal(XmlResult.CharRefOutOfRange, XmlLexer.DecodeReference("&#x1;", out length,
            output));
        Assert.Equal(XmlResult.Ok, XmlLexer.DecodeReference("&#x9;", out length, output));

        Assert.True(XmlLexer.IsValidXmlChar(0x09));
        Assert.True(XmlLexer.IsValidXmlChar(0x20));
        Assert.False(XmlLexer.IsValidXmlChar(0x00));
        Assert.False(XmlLexer.IsValidXmlChar(0xD800));
        Assert.True(XmlLexer.IsValidXmlChar(0x10FFFF));
        Assert.False(XmlLexer.IsValidXmlChar(0x110000));
    }

    /// The Beef appended into a UTF-8 string, where a codepoint above ASCII becomes two, three or
    /// four BYTES. A C# string is UTF-16, so the same three references become one, one and two
    /// CHARS: the unit changed, the decoding did not.
    [Fact]
    public void CharacterReferencesEncodeAsUtf16()
    {
        StringBuilder output = new StringBuilder();

        Assert.Equal(XmlResult.Ok, XmlLexer.DecodeReference("&#xE9;", out int length, output));
        Assert.Equal(1, output.Length);
        Assert.Equal("é", output.ToString());

        _ = output.Clear();
        Assert.Equal(XmlResult.Ok, XmlLexer.DecodeReference("&#x20AC;", out length, output));
        Assert.Equal(1, output.Length);
        Assert.Equal("€", output.ToString());

        // Above the BMP: a surrogate pair, which is two chars and one codepoint.
        _ = output.Clear();
        Assert.Equal(XmlResult.Ok, XmlLexer.DecodeReference("&#x1F600;", out length, output));
        Assert.Equal(2, output.Length);
        Assert.Equal("\U0001F600", output.ToString());
    }

    [Fact]
    public void HexDigitValue()
    {
        Assert.Equal(0, XmlLexer.HexDigitValue('0'));
        Assert.Equal(9, XmlLexer.HexDigitValue('9'));
        Assert.Equal(10, XmlLexer.HexDigitValue('A'));
        Assert.Equal(15, XmlLexer.HexDigitValue('f'));
        Assert.Equal(-1, XmlLexer.HexDigitValue('g'));
        Assert.True(XmlLexer.IsHexDigit('a'));
        Assert.False(XmlLexer.IsHexDigit('g'));
    }
}
