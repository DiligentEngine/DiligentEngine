using System.Text;
using Xunit;
using static Diligent.Xml.XmlFragment;

namespace Diligent.Xml.Tests;

/// Writing trees back out: escaping, the two layouts, and the round trip that makes the writer
/// usable for storage.
public class WriterTests
{
    private static string Write(XmlElement element, bool compact = false) =>
        ToXml(element, compact);

    [Fact]
    public void SimpleElement()
    {
        XmlElement element = new XmlElement("root");
        Assert.Equal("<root/>", Write(element)); // no children writes self closing
    }

    [Fact]
    public void ElementWithContent()
    {
        XmlElement element = new XmlElement("name");
        element.SetTextContent("value");

        // One text child stays on the line with its tags: breaking it would add whitespace to
        // the content that reading it back would have to decide about.
        Assert.Equal("<name>value</name>", Write(element));
    }

    [Fact]
    public void Attributes()
    {
        XmlElement element = new XmlElement("e");
        element.SetAttribute("a", "1");
        element.SetAttribute("b", "2");
        Assert.Equal("<e a=\"1\" b=\"2\"/>", Write(element));
    }

    [Fact]
    public void TextEscaping()
    {
        XmlElement element = new XmlElement("e");
        element.SetTextContent("a < b & c > d");

        // A quote is data inside text, so it is left alone.
        element.AppendChild(new XmlText(" \"quoted\""));
        Assert.Equal("<e>a &lt; b &amp; c &gt; d \"quoted\"</e>", Write(element, true));
    }

    [Fact]
    public void AttributeEscaping()
    {
        XmlElement element = new XmlElement("e");
        element.SetAttribute("a", "x < y & \"z\" 'w'");
        Assert.Equal("<e a=\"x &lt; y &amp; &quot;z&quot; &apos;w&apos;\"/>", Write(element));

        // Whitespace becomes character references, because attribute values are normalised on the
        // way back in and a tab would otherwise come back as a space.
        XmlElement ws = new XmlElement("e");
        ws.SetAttribute("a", "x\ty\nz\r");
        Assert.Equal("<e a=\"x&#x9;y&#xA;z&#xD;\"/>", Write(ws));
    }

    [Fact]
    public void CompactModeIsOneLine()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a>1</a><b>2</b></root>"));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;
        settings.OmitDeclaration = true;

        string output = document.ToXml(settings);
        Assert.Equal("<root><a>1</a><b>2</b></root>", output);
        Assert.DoesNotContain('\n', output);
    }

    [Fact]
    public void Indentation()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a>1</a></root>"));
        Assert.Equal("<root>\n\t<a>1</a>\n</root>", document.ToXml());
    }

    [Fact]
    public void CustomIndentString()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a>1</a></root>"));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.IndentString = "  ";
        Assert.Equal("<root>\n  <a>1</a>\n</root>", document.ToXml(settings));

        // Indent off puts everything at the margin but keeps the line breaks.
        settings.Indent = false;
        Assert.Equal("<root>\n<a>1</a>\n</root>", document.ToXml(settings));
    }

    [Fact]
    public void CDataCommentAndInstruction()
    {
        XmlElement element = new XmlElement("root");
        element.AppendChild(new XmlCData("<raw>"));
        Assert.Equal("<root><![CDATA[<raw>]]></root>", Write(element, true));

        XmlElement withComment = new XmlElement("root");
        withComment.AppendChild(new XmlComment(" note "));
        withComment.AppendChild(new XmlProcessingInstruction("pi", "data"));
        Assert.Equal("<root><!-- note --><?pi data?></root>", Write(withComment, true));
    }

    [Fact]
    public void DeclarationIsWrittenOnceAndCanBeOmitted()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<?xml version=\"1.0\" encoding=\"utf-8\"?><root/>"));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;

        Assert.Equal("<?xml version=\"1.0\" encoding=\"utf-8\"?><root/>", document.ToXml(settings));

        settings.OmitDeclaration = true;
        Assert.Equal("<root/>", document.ToXml(settings));
    }

    /// Parse, write, parse again: the second document has to say the same thing as the first,
    /// which is the property that makes the writer usable for storage.
    [Fact]
    public void RoundTrip()
    {
        string source = "<?xml version=\"1.0\" encoding=\"utf-8\"?><config version=\"2\">"
            + "<item name=\"a\">1</item><item name=\"b\">2</item>"
            + "<raw><![CDATA[x < y]]></raw></config>";

        XmlDocument first = new XmlDocument();
        Assert.Equal(XmlResult.Ok, first.Parse(source));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;

        string written = first.ToXml(settings);
        Assert.Equal(source, written);

        XmlDocument second = new XmlDocument();
        Assert.Equal(XmlResult.Ok, second.Parse(written));

        // And it is stable across a second pass.
        Assert.Equal(written, second.ToXml(settings));
    }

    /// Escaped text has to survive the round trip as the ORIGINAL characters, not as the escapes:
    /// a document written twice must not grow &amp;amp;.
    [Fact]
    public void EscapingIsStableAcrossARoundTrip()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<e a=\"x &amp; y\">p &lt; q</e>"));
        Assert.Equal("x & y", document.RootElement!.GetAttribute("a"));
        Assert.Equal("p < q", document.RootElement.InnerText);

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;
        settings.OmitDeclaration = true;

        string written = document.ToXml(settings);
        Assert.Equal("<e a=\"x &amp; y\">p &lt; q</e>", written);

        XmlDocument again = new XmlDocument();
        Assert.Equal(XmlResult.Ok, again.Parse(written));
        Assert.Equal("p < q", again.RootElement!.InnerText); // not double escaped
    }

    [Fact]
    public void EscapeHelpers()
    {
        StringBuilder output = new StringBuilder();

        XmlEscape.EscapeText("a & b < c > d", output);
        Assert.Equal("a &amp; b &lt; c &gt; d", output.ToString());

        _ = output.Clear();
        XmlEscape.EscapeText("plain", output);
        Assert.Equal("plain", output.ToString());

        _ = output.Clear();
        XmlEscape.EscapeAttributeValue("\"'&<>", output);
        Assert.Equal("&quot;&apos;&amp;&lt;&gt;", output.ToString());
    }

    [Fact]
    public void MixedContent()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<p>before<b>bold</b>after</p>"));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;
        settings.OmitDeclaration = true;

        Assert.Equal("<p>before<b>bold</b>after</p>", document.ToXml(settings));
    }

    [Fact]
    public void NestedElementsCompact()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<a><b><c/></b></a>"));

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;
        settings.OmitDeclaration = true;

        Assert.Equal("<a><b><c/></b></a>", document.ToXml(settings));
    }

    /// OuterXml on a node writes that node and its subtree, without a declaration.
    [Fact]
    public void OuterXmlOfANode()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><child a=\"1\">t</child></root>"));

        XmlElement child = document.RootElement!.FirstChildElement!;
        Assert.Equal("<child a=\"1\">t</child>", child.OuterXml);
    }
}
