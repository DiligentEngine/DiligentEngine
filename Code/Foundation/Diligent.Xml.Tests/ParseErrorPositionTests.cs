using Xunit;

namespace Diligent.Xml.Tests;

/// Where a parse failed, not just that it did.
///
/// An error code alone makes a person hunt through the file, and a position that is declared but
/// never updated is worse than none: it always says line one.
public class ParseErrorPositionTests
{
    private static void Fails(string text, int line, int column)
    {
        XmlDocument document = new XmlDocument();
        XmlResult result = document.Parse(text);
        Assert.NotEqual(XmlResult.Ok, result); // this input is supposed to fail
        Assert.Equal(line, document.ErrorLine);
        Assert.Equal(column, document.ErrorColumn);
    }

    [Fact]
    public void AGoodParseReportsTheStartOfTheFile()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root/>"));
        Assert.Equal(1, document.ErrorLine);
        Assert.Equal(1, document.ErrorColumn);
    }

    [Fact]
    public void AFreshDocumentReportsTheStartOfTheFile()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(1, document.ErrorLine);
        Assert.Equal(1, document.ErrorColumn);
    }

    /// The whole point: an error several lines in reports that line, not the first.
    [Fact]
    public void AFailureIsLocatedOnItsOwnLine()
    {
        // Line three: the name "b" was read, did not match "a", and the parser stopped on the
        // ">" that follows it.
        Fails("<root>\n  <a>\n  </b>\n</root>", 3, 6);
    }

    /// The column is where the parser STOPPED, which is just past what it rejected: a close tag's
    /// name has to be read before it can be compared.
    [Fact]
    public void TheColumnIsWhereTheParserStopped()
    {
        // "<root><a></b" is twelve characters, so it stops on the ">" at column thirteen.
        Fails("<root><a></b></root>", 1, 13);
    }

    /// Both line endings, and the pair counted once, so the LINE is the same for all three even
    /// though the offsets differ.
    [Fact]
    public void EveryLineEndingConventionCountsTheSame()
    {
        Fails("<root>\n<a>\n</b>\n</root>", 3, 4);
        Fails("<root>\r\n<a>\r\n</b>\r\n</root>", 3, 4);
        Fails("<root>\r<a>\r</b>\r</root>", 3, 4);
    }

    /// A failure at the very end of the input reports the end rather than running past it.
    [Fact]
    public void AFailureAtTheEndReportsTheEnd()
    {
        XmlDocument document = new XmlDocument();
        Assert.NotEqual(XmlResult.Ok, document.Parse("<root>\n<a>")); // an unclosed element
        Assert.Equal(2, document.ErrorLine);
    }

    /// Empty input fails at the start rather than at some computed offset into nothing.
    [Fact]
    public void EmptyInputFailsAtTheStart() => Fails("", 1, 1);

    /// Parsing again resets it, so a document that failed once and then parsed something good
    /// does not keep reporting the old position.
    [Fact]
    public void APositionDoesNotSurviveTheNextParse()
    {
        XmlDocument document = new XmlDocument();
        Assert.NotEqual(XmlResult.Ok, document.Parse("<root>\n\n\n</b>"));
        Assert.True(document.ErrorLine > 1);

        Assert.Equal(XmlResult.Ok, document.Parse("<root/>"));
        Assert.Equal(1, document.ErrorLine);
        Assert.Equal(1, document.ErrorColumn);
    }

    /// The column counts CHARACTERS as a person would count them, so one that takes more than
    /// one unit of the string advances it by one.
    ///
    /// The Beef made this point with U+00E9, which is two UTF-8 bytes and would have counted
    /// twice. In UTF-16 that character is a single char, so the case that proves the rule here is
    /// one above the BMP: U+1F600 is a surrogate PAIR, two chars and one character.
    [Fact]
    public void TheColumnCountsCharactersNotUnits()
    {
        XmlDocument document = new XmlDocument();

        // The same document twice, once with a character made of two chars and once with a
        // single-char one in its place. The reported column must be identical.
        Assert.Equal(XmlResult.TagMismatch, document.Parse("<r\U0001F600></x>"));
        Assert.Equal(1, document.ErrorLine);
        int afterSurrogatePair = document.ErrorColumn;

        Assert.Equal(XmlResult.TagMismatch, document.Parse("<re></x>"));
        Assert.Equal(afterSurrogatePair, document.ErrorColumn);

        // And the one the Beef used, which is one char either way.
        Assert.Equal(XmlResult.TagMismatch, document.Parse("<ré></x>"));
        Assert.Equal(afterSurrogatePair, document.ErrorColumn);
    }
}
