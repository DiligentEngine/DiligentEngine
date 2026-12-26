using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.Xml.Tests;

/// Reading documents: every construct, the settings that change what is kept, and what each
/// malformed document answers with.
public class ParserTests
{
    [Fact]
    public void EmptyAndSelfClosingElements()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root/>"));
        Assert.NotNull(document.RootElement);
        Assert.Equal("root", document.RootElement.TagName);
        Assert.False(document.RootElement.HasChildren);

        Assert.Equal(XmlResult.Ok, document.Parse("<root></root>"));
        Assert.Equal("root", document.RootElement!.TagName);
        Assert.False(document.RootElement.HasChildren);

        Assert.Equal(XmlResult.Ok, document.Parse("<root  />")); // whitespace before the close
    }

    [Fact]
    public void ADocumentTypeDeclarationIsSteppedOver()
    {
        XmlDocument document = new XmlDocument();
        const string plist = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" "
            + "\"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\"><dict/></plist>";
        Assert.Equal(XmlResult.Ok, document.Parse(plist));
        Assert.Equal("plist", document.RootElement!.TagName);

        // An internal subset may hold a '>' that does not end the declaration, as may quoted text.
        const string subset = "<!-- before --><!DOCTYPE note [<!ELEMENT note (#PCDATA)>"
            + "<!ENTITY a \"x>y\">]><note>hi</note>";
        Assert.Equal(XmlResult.Ok, document.Parse(subset));
        Assert.Equal("hi", document.RootElement!.InnerText);

        Assert.Equal(XmlResult.UnexpectedEndOfFile, document.Parse("<!DOCTYPE note [<!ELEMENT"));
    }

    [Fact]
    public void ElementWithText()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root>hello</root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal(1, root.ChildCount);
        Assert.Equal(XmlNodeType.Text, root.FirstChild!.NodeType);
        Assert.Equal("hello", root.InnerText);
    }

    [Fact]
    public void ElementWithAttributes()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root a=\"1\" b='2' c=\"\"/>"));

        XmlElement root = document.RootElement!;
        Assert.Equal(3, root.AttributeCount);
        Assert.Equal("1", root.GetAttribute("a"));
        Assert.Equal("2", root.GetAttribute("b")); // either quote works
        Assert.Equal(string.Empty, root.GetAttribute("c"));
        Assert.True(root.HasAttribute("a"));
        Assert.False(root.HasAttribute("d"));

        // Whitespace around the equals.
        Assert.Equal(XmlResult.Ok, document.Parse("<root a = \"1\" />"));
        Assert.Equal("1", document.RootElement!.GetAttribute("a"));
    }

    [Fact]
    public void NestedElements()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<a><b><c>deep</c></b></a>"));

        XmlElement a = document.RootElement!;
        Assert.Equal("a", a.TagName);

        XmlElement? b = a.FirstChildElement;
        Assert.NotNull(b);
        Assert.Equal("b", b.TagName);

        XmlElement? c = b.FirstChildElement;
        Assert.NotNull(c);
        Assert.Equal("c", c.TagName);
        Assert.Equal("deep", c.InnerText);
        Assert.Equal("deep", a.InnerText); // inner text reaches the whole subtree
    }

    [Fact]
    public void Declaration()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<?xml version=\"1.0\"?><root/>"));
        Assert.NotNull(document.Declaration);
        Assert.Equal("1.0", document.Declaration.Version);

        Assert.Equal(XmlResult.Ok, document.Parse(
            "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?><root/>"));
        Assert.Equal("utf-8", document.Declaration!.Encoding);
        Assert.Equal("yes", document.Declaration.Standalone);

        // Version is required, and a declaration must come first.
        Assert.Equal(XmlResult.DeclarationVersion,
            document.Parse("<?xml encoding=\"utf-8\"?><root/>"));
        Assert.Equal(XmlResult.DeclarationPosition,
            document.Parse("<root/><?xml version=\"1.0\"?>"));
    }

    [Fact]
    public void CData()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root><![CDATA[<b>not markup</b> & raw]]></root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal(1, root.ChildCount);
        Assert.Equal(XmlNodeType.CData, root.FirstChild!.NodeType);
        Assert.Equal("<b>not markup</b> & raw", root.InnerText);

        Assert.Equal(XmlResult.CDataUnclosed, document.Parse("<root><![CDATA[unclosed</root>"));
    }

    [Fact]
    public void Comment()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><!-- a note --></root>"));
        Assert.Equal(XmlNodeType.Comment, document.RootElement!.FirstChild!.NodeType);
        Assert.Equal(" a note ", ((XmlComment)document.RootElement.FirstChild).Text);
        Assert.Equal(string.Empty, document.RootElement.InnerText); // not content

        // Before and after the root, which is where a licence header lives.
        Assert.Equal(XmlResult.Ok, document.Parse("<!-- before --><root/><!-- after -->"));
        Assert.Equal(XmlResult.CommentIllegalSequence,
            document.Parse("<root><!-- a -- b --></root>"));
        Assert.Equal(XmlResult.CommentUnclosed, document.Parse("<root><!-- unclosed</root>"));
    }

    /// Ignoring comments still parses them, so a malformed one is an error either way.
    [Fact]
    public void IgnoredCommentsAreStillChecked()
    {
        XmlDocument document = new XmlDocument();
        XmlParseSettings settings = XmlParseSettings.Default;
        settings.IgnoreComments = true;

        Assert.Equal(XmlResult.Ok, document.Parse("<root><!-- a note --><x/></root>", settings));
        Assert.Equal(1, document.RootElement!.ChildCount); // the comment was not attached
        Assert.Equal(XmlResult.CommentIllegalSequence,
            document.Parse("<root><!-- a -- b --></root>", settings));
    }

    [Fact]
    public void ProcessingInstruction()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><?target some data?></root>"));

        XmlProcessingInstruction? instruction =
            document.RootElement!.FirstChild as XmlProcessingInstruction;
        Assert.NotNull(instruction);
        Assert.Equal("target", instruction.Target);
        Assert.Equal("some data", instruction.Data);

        XmlParseSettings settings = XmlParseSettings.Default;
        settings.IgnoreProcessingInstructions = true;
        Assert.Equal(XmlResult.Ok, document.Parse("<root><?target data?><x/></root>", settings));
        Assert.Equal(1, document.RootElement!.ChildCount);
    }

    [Fact]
    public void MixedContentAndPreserveWhitespace()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root>text<b>bold</b>more</root>"));
        Assert.Equal(3, document.RootElement!.ChildCount);
        Assert.Equal("textboldmore", document.RootElement.InnerText);

        // Formatting between elements is dropped by default.
        Assert.Equal(XmlResult.Ok, document.Parse("<root>\n\t<a/>\n\t<b/>\n</root>"));
        Assert.Equal(2, document.RootElement!.ChildCount); // only the two elements

        XmlParseSettings settings = XmlParseSettings.Default;
        settings.PreserveWhitespace = true;
        Assert.Equal(XmlResult.Ok, document.Parse("<root>\n\t<a/>\n</root>", settings));
        Assert.Equal(3, document.RootElement!.ChildCount); // the whitespace either side is kept
    }

    [Fact]
    public void EntitiesAndCharacterReferences()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root>&lt;tag&gt; &amp; &quot;q&quot; &apos;a&apos;</root>"));
        Assert.Equal("<tag> & \"q\" 'a'", document.RootElement!.InnerText);

        Assert.Equal(XmlResult.Ok, document.Parse("<root>&#65;&#x42;</root>"));
        Assert.Equal("AB", document.RootElement!.InnerText);

        Assert.Equal(XmlResult.EntityUnknown, document.Parse("<root>&nope;</root>"));
    }

    [Fact]
    public void Namespaces()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root xmlns:a=\"urn:a\"><a:child a:attr=\"v\"/></root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal("urn:a", root.ResolveNamespacePrefix("a"));

        XmlElement child = root.FirstChildElement!;
        Assert.Equal("a:child", child.TagName);
        Assert.Equal("a", child.Prefix);
        Assert.Equal("child", child.LocalName);
        Assert.Equal("urn:a", child.ResolveNamespacePrefix("a")); // inherited from the parent
    }

    [Fact]
    public void ErrorCases()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.NoRootElement, document.Parse(""));
        Assert.Equal(XmlResult.NoRootElement, document.Parse("   "));
        Assert.Equal(XmlResult.NoRootElement, document.Parse("not markup"));
        Assert.Equal(XmlResult.TagUnexpectedClose, document.Parse("</root>"));
        Assert.Equal(XmlResult.TagMismatch, document.Parse("<a></b>"));
        Assert.Equal(XmlResult.UnexpectedEndOfFile, document.Parse("<a>"));
        Assert.Equal(XmlResult.MultipleRoots, document.Parse("<a/><b/>"));
        Assert.Equal(XmlResult.ContentAfterRoot, document.Parse("<a/>trailing"));
        Assert.Equal(XmlResult.TagInvalid, document.Parse("<1bad/>"));
        Assert.Equal(XmlResult.AttributeMissingEquals, document.Parse("<a x/>"));
        Assert.Equal(XmlResult.AttributeMissingQuote, document.Parse("<a x=bare/>"));
        Assert.Equal(XmlResult.AttributeDuplicate, document.Parse("<a x=\"1\" x=\"2\"/>"));
    }

    /// Whitespace after the root is not content, so it is not an error either.
    [Fact]
    public void WhitespaceAroundTheRoot()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("  <root/>  "));
        Assert.Equal(XmlResult.Ok, document.Parse("\n<root/>\n"));
        Assert.Equal(XmlResult.Ok, document.Parse("<root/>\n\t "));
    }

    /// Reparsing has to leave nothing of the previous document behind.
    [Fact]
    public void ReparsingReplacesEverything()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<?xml version=\"1.0\"?><first><a/><b/></first>"));
        Assert.Equal("first", document.RootElement!.TagName);
        Assert.NotNull(document.Declaration);

        Assert.Equal(XmlResult.Ok, document.Parse("<second/>"));
        Assert.Equal("second", document.RootElement!.TagName);
        Assert.Null(document.Declaration); // the previous declaration is gone
        Assert.Equal(1, document.ChildCount);

        // And after a FAILED parse the tree is empty rather than half built.
        Assert.Equal(XmlResult.TagMismatch, document.Parse("<a></b>"));
        Assert.Equal(XmlResult.Ok, document.Parse("<third/>"));
        Assert.Equal("third", document.RootElement!.TagName);
    }

    [Fact]
    public void ComplexDocument()
    {
        string source = """
            <?xml version="1.0" encoding="utf-8"?>
            <!-- a config -->
            <config xmlns:app="urn:app" version="2">
            	<app:setting name="width">1920</app:setting>
            	<app:setting name="height">1080</app:setting>
            	<paths>
            		<path><![CDATA[C:\data & more]]></path>
            	</paths>
            	<?build note?>
            </config>
            """;

        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(source));

        XmlElement root = document.RootElement!;
        Assert.Equal("config", root.TagName);
        Assert.Equal("2", root.GetAttribute("version"));
        Assert.Equal("urn:app", root.ResolveNamespacePrefix("app"));

        List<XmlElement> settings = [];
        root.GetChildElements("app:setting", settings);
        Assert.Equal(2, settings.Count);
        Assert.Equal("width", settings[0].GetAttribute("name"));
        Assert.Equal("1920", settings[0].InnerText);

        List<XmlElement> all = [];
        document.GetElementsByTagName("", all);
        Assert.Equal(5, all.Count);
    }

    /// What reads a document (a GUI's markup loader, its cook) says where an element it drops is:
    /// each element and attribute knows the line it began on, and one made in code none.
    [Fact]
    public void EachElementAndAttributeKnowsTheLineItBeganOn()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(
            "<?xml version=\"1.0\"?>\n<root>\n  <a x=\"1\"\n     y=\"2\"/>\n\n  <b><c/></b>\n</root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal(2u, root.Line);

        XmlElement a = root.GetFirstChildElement("a")!;
        Assert.Equal(3u, a.Line);
        Assert.Equal(3u, a.GetAttributeNode("x")!.Line);
        Assert.Equal(4u, a.GetAttributeNode("y")!.Line); // an attribute on a line of its own

        XmlElement b = root.GetFirstChildElement("b")!;
        Assert.Equal(6u, b.Line);
        Assert.Equal(6u, b.GetFirstChildElement("c")!.Line);

        // Counted as an error's line is: CRLF is one ending, a lone CR one too.
        Assert.Equal(XmlResult.Ok, document.Parse("<root>\r\n<a/>\r<b/></root>"));
        Assert.Equal(2u, document.RootElement!.GetFirstChildElement("a")!.Line);
        Assert.Equal(3u, document.RootElement.GetFirstChildElement("b")!.Line);

        // Parsed again: counted afresh.
        Assert.Equal(XmlResult.Ok, document.Parse("<only/>"));
        Assert.Equal(1u, document.RootElement!.Line);

        XmlElement made = document.CreateElement("made");
        Assert.Equal(0u, made.Line);
        document.RootElement.AppendChild(made);
    }

    /// Each element is a call with no limit of its own: a file of nested elements ran out the
    /// stack of whatever parsed it (a scene, an asset, a project file).
    [Fact]
    public void ADocumentNestedPastTheLimitIsRefused()
    {
        static string Nested(int depth)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < depth; i++)
            {
                _ = text.Append("<a>");
            }

            for (int i = 0; i < depth; i++)
            {
                _ = text.Append("</a>");
            }

            return text.ToString();
        }

        XmlDocument fits = new XmlDocument();
        Assert.Equal(XmlResult.Ok, fits.Parse(Nested(500)));

        XmlDocument deep = new XmlDocument();
        Assert.Equal(XmlResult.NestingTooDeep, deep.Parse(Nested(200000)));
        Assert.Equal("Elements are nested too deep", XmlResult.NestingTooDeep.Describe());

        // The count is of OPEN elements: siblings past the limit in number are not nested.
        StringBuilder siblings = new StringBuilder("<r>");
        for (int i = 0; i < 600; i++)
        {
            _ = siblings.Append("<a></a>");
        }

        _ = siblings.Append("</r>");

        XmlDocument wide = new XmlDocument();
        Assert.Equal(XmlResult.Ok, wide.Parse(siblings.ToString()));
    }

    /// A root element limit keeps the leading elements and leaves the rest unread: a reader that
    /// needs only a document's first elements need not parse, or even have, the rest.
    [Fact]
    public void ARootElementLimitKeepsTheLeadingElementsAndLeavesTheRestUnread()
    {
        XmlParseSettings settings = XmlParseSettings.Default;
        settings.RootElementLimit = 2;

        // The text stops in the middle of the third element: what follows the limit is never read.
        // Only the root's own children count, not those nested in them.
        XmlDocument cut = new XmlDocument();
        Assert.Equal(XmlResult.Ok, cut.Parse(
            "<root>\n  <a><x/><y/>1</a>\n  <!-- between -->\n  <b x=\"2\"><c/></b>\n  <payload><never",
            settings));
        Assert.True(cut.StoppedAtLimit);
        XmlElement? root = cut.RootElement;
        Assert.NotNull(root);
        int elements = 0;
        foreach (XmlNode child in root.Children)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                elements++;
            }
        }

        Assert.Equal(2, elements);
        Assert.NotNull(root.GetFirstChildElement("b"));
        Assert.Null(root.GetFirstChildElement("payload"));

        // A document with fewer elements than the limit parses whole, and is checked whole.
        XmlDocument small = new XmlDocument();
        settings.RootElementLimit = 5;
        Assert.Equal(XmlResult.Ok, small.Parse("<root><a/><b/></root>", settings));
        Assert.False(small.StoppedAtLimit);
        Assert.Equal(XmlResult.UnexpectedEndOfFile, small.Parse("<root><a/><b/>", settings));

        // An error before the limit is still an error.
        settings.RootElementLimit = 2;
        Assert.Equal(XmlResult.TagMismatch, small.Parse("<root><a></b><c/></root>", settings));

        // No limit (the default) parses everything.
        XmlDocument whole = new XmlDocument();
        Assert.NotEqual(XmlResult.Ok, whole.Parse("<root><a/><b/><payload><never"));
    }
}
