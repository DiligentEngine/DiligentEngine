using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.Xml.Tests;

/// The node types and the tree they form.
public class NodeTests
{
    [Fact]
    public void ElementCreation()
    {
        XmlElement element = new XmlElement("div");
        Assert.Equal("div", element.TagName);
        Assert.Equal(XmlNodeType.Element, element.NodeType);
        Assert.Equal(string.Empty, element.Prefix);
        Assert.Equal("div", element.LocalName);

        element.SetTagName("ns:span");
        Assert.Equal("ns", element.Prefix);
        Assert.Equal("span", element.LocalName);
    }

    [Fact]
    public void ElementCreationWithNamespace()
    {
        XmlElement element = new XmlElement("a", "child", "urn:a");
        Assert.Equal("a:child", element.TagName); // the tag name is rebuilt from the parts
        Assert.Equal("a", element.Prefix);
        Assert.Equal("child", element.LocalName);
        Assert.Equal("urn:a", element.NamespaceUri);

        // No prefix means no colon.
        XmlElement bare = new XmlElement("", "child", "urn:a");
        Assert.Equal("child", bare.TagName);
    }

    [Fact]
    public void AttributeManipulation()
    {
        XmlElement element = new XmlElement("e");
        element.SetAttribute("a", "1");
        element.SetAttribute("b", "2");
        Assert.Equal(2, element.AttributeCount);
        Assert.Equal("1", element.GetAttribute("a"));

        // Setting an existing name replaces rather than duplicating.
        element.SetAttribute("a", "9");
        Assert.Equal(2, element.AttributeCount);
        Assert.Equal("9", element.GetAttribute("a"));

        Assert.Equal(string.Empty, element.GetAttribute("missing")); // absent reads as empty
        Assert.False(element.HasAttribute("missing"));

        element.RemoveAttribute("a");
        Assert.Equal(1, element.AttributeCount);
        Assert.False(element.HasAttribute("a"));

        element.ClearAttributes();
        Assert.Equal(0, element.AttributeCount);
    }

    /// RemoveAttributeNode hands the node back: the Beef's point was that it alone did not
    /// delete, and what survives the collector is that it alone is worth calling for the node.
    [Fact]
    public void RemoveAttributeNodeDetaches()
    {
        XmlElement element = new XmlElement("e");
        element.SetAttribute("a", "1");

        XmlAttribute? node = element.GetAttributeNode("a");
        Assert.NotNull(node);
        Assert.Same(element, node.OwnerElement);

        element.RemoveAttributeNode(node);
        Assert.Equal(0, element.AttributeCount);
        Assert.Null(node.OwnerElement); // it no longer belongs to the element
        Assert.Equal("1", node.Value); // and it is still alive
    }

    [Fact]
    public void ChildManipulation()
    {
        XmlElement parent = new XmlElement("parent");
        XmlElement a = new XmlElement("a");
        XmlElement b = new XmlElement("b");

        parent.AppendChild(a);
        parent.AppendChild(b);
        Assert.Equal(2, parent.ChildCount);
        Assert.Same(a, parent.FirstChild);
        Assert.Same(b, parent.LastChild);
        Assert.Same(parent, a.Parent);

        XmlElement c = new XmlElement("c");
        parent.PrependChild(c);
        Assert.Same(c, parent.FirstChild);
        Assert.Equal(3, parent.ChildCount);

        parent.RemoveChild(c);
        Assert.Equal(2, parent.ChildCount);
        Assert.Null(c.Parent);

        parent.ClearChildren();
        Assert.Equal(0, parent.ChildCount);
        Assert.False(parent.HasChildren);
    }

    [Fact]
    public void InsertBeforeAndAfter()
    {
        XmlElement parent = new XmlElement("parent");
        XmlElement a = new XmlElement("a");
        XmlElement c = new XmlElement("c");
        parent.AppendChild(a);
        parent.AppendChild(c);

        XmlElement b = new XmlElement("b");
        parent.InsertBefore(b, c);
        Assert.Equal(3, parent.ChildCount);
        Assert.Same(b, a.NextSibling);
        Assert.Same(c, b.NextSibling);
        Assert.Same(b, c.PrevSibling);

        XmlElement d = new XmlElement("d");
        parent.InsertAfter(d, c);
        Assert.Same(d, parent.LastChild);

        // A null reference appends or prepends, since there is nothing to sit beside.
        XmlElement first = new XmlElement("first");
        parent.InsertAfter(first, null);
        Assert.Same(first, parent.FirstChild);

        XmlElement last = new XmlElement("last");
        parent.InsertBefore(last, null);
        Assert.Same(last, parent.LastChild);
    }

    [Fact]
    public void TreeNavigation()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root>text<a/><b/>more</root>"));

        XmlElement root = document.RootElement!;

        // The element accessors skip text, which is what makes them useful.
        XmlElement? a = root.FirstChildElement;
        Assert.NotNull(a);
        Assert.Equal("a", a.TagName);

        XmlElement? b = a.NextSiblingElement;
        Assert.NotNull(b);
        Assert.Equal("b", b.TagName);

        Assert.Null(b.NextSiblingElement);
        Assert.Same(b, root.LastChildElement);
        Assert.Same(a, b.PrevSiblingElement);
        Assert.Null(a.PrevSiblingElement);

        Assert.Same(b, root.GetFirstChildElement("b"));
        Assert.Null(root.GetFirstChildElement("nope"));
    }

    [Fact]
    public void ChildEnumeration()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a/><b/><c/></root>"));

        StringBuilder names = new StringBuilder();
        foreach (XmlNode child in document.RootElement!.Children)
        {
            if (child is XmlElement element)
            {
                _ = names.Append(element.TagName);
            }
        }

        Assert.Equal("abc", names.ToString());
    }

    [Fact]
    public void GetChildElements()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a/><b/><a/><c><a/></c></root>"));

        List<XmlElement> matching = [];
        document.RootElement!.GetChildElements("a", matching);
        Assert.Equal(2, matching.Count); // direct children only, not the nested one

        List<XmlElement> all = [];
        document.RootElement.GetChildElements("", all);
        Assert.Equal(4, all.Count); // an empty name matches every element
    }

    [Fact]
    public void GetDescendantElements()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><a/><b><a/><c><a/></c></b></root>"));

        List<XmlElement> matching = [];
        document.RootElement!.GetDescendantElements("a", matching);
        Assert.Equal(3, matching.Count); // the whole subtree

        List<XmlElement> all = [];
        document.RootElement.GetDescendantElements("", all);
        Assert.Equal(5, all.Count);
    }

    [Fact]
    public void TextContent()
    {
        XmlElement element = new XmlElement("e");
        element.SetTextContent("hello");
        Assert.Equal(1, element.ChildCount);
        Assert.Equal("hello", element.InnerText);

        // Setting replaces everything that was there.
        element.SetTextContent("world");
        Assert.Equal(1, element.ChildCount);
        Assert.Equal("world", element.InnerText);

        // Empty means no child at all, not an empty one.
        element.SetTextContent("");
        Assert.Equal(0, element.ChildCount);
    }

    [Fact]
    public void TextNode()
    {
        XmlText text = new XmlText("hello");
        Assert.Equal(XmlNodeType.Text, text.NodeType);
        Assert.Equal("hello", text.Text);
        Assert.False(text.IsWhitespace);

        text.AppendText(" world");
        Assert.Equal("hello world", text.Text);

        XmlText blank = new XmlText("  \t\n ");
        Assert.True(blank.IsWhitespace);

        XmlText empty = new XmlText("");
        Assert.True(empty.IsWhitespace); // nothing but whitespace, vacuously

        // The flag follows the text rather than being set once.
        blank.SetText("x");
        Assert.False(blank.IsWhitespace);
        blank.Clear();
        Assert.True(blank.IsWhitespace);
    }

    [Fact]
    public void CDataNode()
    {
        XmlCData cdata = new XmlCData("<raw> & stuff");
        Assert.Equal(XmlNodeType.CData, cdata.NodeType);
        Assert.Equal("<raw> & stuff", cdata.Data);
        Assert.Equal("<raw> & stuff", cdata.InnerText);

        // Written verbatim rather than escaped, which is the point of a CDATA section.
        Assert.Equal("<![CDATA[<raw> & stuff]]>", cdata.OuterXml);
    }

    [Fact]
    public void CommentNode()
    {
        XmlComment comment = new XmlComment(" note ");
        Assert.Equal(XmlNodeType.Comment, comment.NodeType);
        Assert.Equal(" note ", comment.Text);
        Assert.Equal(string.Empty, comment.InnerText); // a comment is not content
        Assert.Equal("<!-- note -->", comment.OuterXml);
    }

    [Fact]
    public void DeclarationNode()
    {
        XmlDeclaration declaration = new XmlDeclaration();
        Assert.Equal("1.0", declaration.Version); // the defaults
        Assert.Equal("utf-8", declaration.Encoding);
        Assert.Equal(string.Empty, declaration.Standalone);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"utf-8\"?>", declaration.OuterXml);

        XmlDeclaration full = new XmlDeclaration("1.1", "utf-16", "yes");
        Assert.Equal("<?xml version=\"1.1\" encoding=\"utf-16\" standalone=\"yes\"?>",
            full.OuterXml);

        // An empty encoding is omitted rather than written as encoding="".
        XmlDeclaration bare = new XmlDeclaration("1.0", "", "");
        Assert.Equal("<?xml version=\"1.0\"?>", bare.OuterXml);
    }

    [Fact]
    public void ProcessingInstructionNode()
    {
        XmlProcessingInstruction instruction = new XmlProcessingInstruction("target",
            "data here");
        Assert.Equal(XmlNodeType.ProcessingInstruction, instruction.NodeType);
        Assert.Equal("target", instruction.Target);
        Assert.Equal(string.Empty, instruction.InnerText);
        Assert.Equal("<?target data here?>", instruction.OuterXml);

        XmlProcessingInstruction bare = new XmlProcessingInstruction("target", "");
        Assert.Equal("<?target?>", bare.OuterXml); // no trailing space
    }

    [Fact]
    public void AttributeNode()
    {
        XmlAttribute attribute = new XmlAttribute("name", "value");
        Assert.Equal(XmlNodeType.Attribute, attribute.NodeType);
        Assert.Equal("name", attribute.Name);
        Assert.Equal("value", attribute.Value);
        Assert.Equal("value", attribute.InnerText);
        Assert.Equal("name=\"value\"", attribute.OuterXml);

        XmlAttribute qualified = new XmlAttribute("ns", "local", "urn:x", "v");
        Assert.Equal("ns:local", qualified.Name);
        Assert.Equal("urn:x", qualified.NamespaceUri);

        // The value is escaped on the way out.
        XmlAttribute escaped = new XmlAttribute("a", "x < y & \"z\"");
        Assert.Equal("a=\"x &lt; y &amp; &quot;z&quot;\"", escaped.OuterXml);
    }

    [Fact]
    public void OwnerDocument()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root><child/></root>"));

        XmlElement root = document.RootElement!;
        Assert.Same(document, root.OwnerDocument);
        Assert.Same(document, root.FirstChildElement!.OwnerDocument); // found by walking up

        // A detached subtree belongs to no document.
        XmlElement orphan = new XmlElement("orphan");
        Assert.Null(orphan.OwnerDocument);
    }

    [Fact]
    public void RemoveFromParent()
    {
        XmlElement parent = new XmlElement("parent");
        XmlElement child = new XmlElement("child");
        parent.AppendChild(child);

        child.RemoveFromParent();
        Assert.Equal(0, parent.ChildCount);
        Assert.Null(child.Parent);

        // Harmless on something that has no parent.
        XmlElement orphan = new XmlElement("orphan");
        orphan.RemoveFromParent();
    }

    /// Setting xmlns binds a namespace as well as storing an attribute.
    [Fact]
    public void NamespaceDeclarationThroughAnAttribute()
    {
        XmlElement element = new XmlElement("root");
        element.SetAttribute("xmlns:a", "urn:a");

        Assert.True(element.HasAttribute("xmlns:a")); // still an attribute
        Assert.Equal("urn:a", element.ResolveNamespacePrefix("a")); // and a binding

        element.SetAttribute("xmlns", "urn:default");
        Assert.Equal("urn:default", element.ResolveNamespacePrefix(""));
    }

    /// The Beef asserted these with Debug.Assert, which compiles out of a release build; here
    /// they throw, so a node attached in two places is caught where it happens rather than as a
    /// sibling chain that loops or loses its tail.
    [Fact]
    public void AttachingAnAttachedNodeThrows()
    {
        XmlElement first = new XmlElement("first");
        XmlElement second = new XmlElement("second");
        XmlElement child = new XmlElement("child");

        first.AppendChild(child);
        _ = Assert.Throws<System.ArgumentException>(() => second.AppendChild(child));
        _ = Assert.Throws<System.ArgumentException>(() => second.PrependChild(child));

        // And removing something that is not a child of this node.
        _ = Assert.Throws<System.ArgumentException>(() => second.RemoveChild(child));
    }
}
