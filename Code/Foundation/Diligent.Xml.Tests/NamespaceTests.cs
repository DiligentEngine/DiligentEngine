using Xunit;

namespace Diligent.Xml.Tests;

/// Namespaces are resolved by LOOKUP rather than stamped onto nodes at parse time: a prefix is
/// looked up when asked, walking outwards, so an inner declaration shadows an outer one without
/// either having to know.
public class NamespaceTests
{
    [Fact]
    public void DefaultNamespace()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root xmlns=\"urn:default\"><child/></root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal("urn:default", root.ResolveNamespacePrefix(""));
        Assert.Equal("urn:default", root.FirstChildElement!.ResolveNamespacePrefix("")); // inherited
    }

    [Fact]
    public void PrefixedNamespace()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root xmlns:a=\"urn:a\" xmlns:b=\"urn:b\"><a:x/></root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal("urn:a", root.ResolveNamespacePrefix("a"));
        Assert.Equal("urn:b", root.ResolveNamespacePrefix("b"));
        Assert.Equal(string.Empty, root.ResolveNamespacePrefix("c")); // nothing binds it

        XmlElement child = root.FirstChildElement!;
        Assert.Equal("a", child.Prefix);
        Assert.Equal("x", child.LocalName);
    }

    [Fact]
    public void Inheritance()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<a xmlns:p=\"urn:p\"><b><c/></b></a>"));

        XmlElement c = document.RootElement!.FirstChildElement!.FirstChildElement!;
        Assert.Equal("c", c.TagName);
        Assert.Equal("urn:p", c.ResolveNamespacePrefix("p")); // found several levels up
    }

    /// An inner declaration shadows an outer one for its subtree, and only for its subtree.
    [Fact]
    public void Override()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(
            "<a xmlns:p=\"urn:outer\"><b xmlns:p=\"urn:inner\"><c/></b><d/></a>"));

        XmlElement a = document.RootElement!;
        XmlElement b = a.FirstChildElement!;
        XmlElement c = b.FirstChildElement!;
        XmlElement d = b.NextSiblingElement!;

        Assert.Equal("urn:outer", a.ResolveNamespacePrefix("p"));
        Assert.Equal("urn:inner", b.ResolveNamespacePrefix("p"));

        // The inner one reaches its children, and not its siblings.
        Assert.Equal("urn:inner", c.ResolveNamespacePrefix("p"));
        Assert.Equal("urn:outer", d.ResolveNamespacePrefix("p"));
    }

    /// Two prefixes are bound by the specification rather than declared, so they resolve even in
    /// a document that says nothing about them.
    [Fact]
    public void ReservedPrefixes()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse("<root/>"));

        XmlElement root = document.RootElement!;
        Assert.Equal(XmlNamespaces.Xml, root.ResolveNamespacePrefix("xml"));
        Assert.Equal(XmlNamespaces.Xmlns, root.ResolveNamespacePrefix("xmlns"));
    }

    [Fact]
    public void IsNamespaceDeclaration()
    {
        XmlAttribute plain = new XmlAttribute("name", "value");
        Assert.False(plain.IsNamespaceDeclaration);
        Assert.Equal(string.Empty, plain.DeclaredNamespaceUri);

        XmlAttribute defaultDeclaration = new XmlAttribute("xmlns", "urn:d");
        Assert.True(defaultDeclaration.IsNamespaceDeclaration);
        Assert.Equal(string.Empty, defaultDeclaration.DeclaredPrefix); // the default binds none
        Assert.Equal("urn:d", defaultDeclaration.DeclaredNamespaceUri);

        XmlAttribute prefixed = new XmlAttribute("xmlns:a", "urn:a");
        Assert.True(prefixed.IsNamespaceDeclaration);
        Assert.Equal("a", prefixed.DeclaredPrefix);
        Assert.Equal("urn:a", prefixed.DeclaredNamespaceUri);
    }

    [Fact]
    public void HelperRules()
    {
        Assert.True(XmlNamespaceHelper.IsReservedPrefix("xml"));
        Assert.True(XmlNamespaceHelper.IsReservedPrefix("xmlns"));
        Assert.False(XmlNamespaceHelper.IsReservedPrefix("a"));

        // Each of the reserved names is bound to the other, and to nothing else.
        Assert.Equal(XmlResult.Ok,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("xml", XmlNamespaces.Xml));
        Assert.Equal(XmlResult.PrefixReserved,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("xml", "urn:other"));
        Assert.Equal(XmlResult.PrefixReserved,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("xmlns", "anything"));
        Assert.Equal(XmlResult.NamespaceInvalid,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("p", XmlNamespaces.Xml));
        Assert.Equal(XmlResult.NamespaceInvalid,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("p", XmlNamespaces.Xmlns));
        Assert.Equal(XmlResult.Ok,
            XmlNamespaceHelper.ValidateNamespaceDeclaration("p", "urn:p"));

        // Any casing of "xml" is reserved.
        Assert.True(XmlNamespaceHelper.StartsWithXml("xmlFoo"));
        Assert.True(XmlNamespaceHelper.StartsWithXml("XML"));
        Assert.True(XmlNamespaceHelper.StartsWithXml("XmL"));
        Assert.False(XmlNamespaceHelper.StartsWithXml("xm"));
        Assert.False(XmlNamespaceHelper.StartsWithXml("axml"));

        XmlNamespaceHelper.SplitQualifiedName("a:b", out string prefix, out string localName);
        Assert.Equal("a", prefix);
        Assert.Equal("b", localName);
    }

    [Fact]
    public void Constants()
    {
        Assert.Equal("http://www.w3.org/XML/1998/namespace", XmlNamespaces.Xml);
        Assert.Equal("http://www.w3.org/2000/xmlns/", XmlNamespaces.Xmlns);
        Assert.Equal("xml", XmlNamespaces.XmlPrefix);
        Assert.Equal("xmlns", XmlNamespaces.XmlnsPrefix);
    }

    /// The reverse lookup: which prefix is bound to a URI.
    [Fact]
    public void ResolveNamespaceUri()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root xmlns:a=\"urn:a\"><child/></root>"));

        XmlElement root = document.RootElement!;
        Assert.Equal("a", root.ResolveNamespaceUri("urn:a"));
        Assert.Equal(string.Empty, root.ResolveNamespaceUri("urn:missing"));
        Assert.Equal("a", root.FirstChildElement!.ResolveNamespaceUri("urn:a")); // walks up too

        Assert.Equal("xml", root.ResolveNamespaceUri(XmlNamespaces.Xml));
        Assert.Equal("xmlns", root.ResolveNamespaceUri(XmlNamespaces.Xmlns));
    }

    [Fact]
    public void MultipleNamespacesOnOneElement()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(
            "<root xmlns=\"urn:d\" xmlns:a=\"urn:a\" xmlns:b=\"urn:b\"/>"));

        XmlElement root = document.RootElement!;
        Assert.Equal("urn:d", root.ResolveNamespacePrefix(""));
        Assert.Equal("urn:a", root.ResolveNamespacePrefix("a"));
        Assert.Equal("urn:b", root.ResolveNamespacePrefix("b"));
        Assert.Equal(3, root.AttributeCount); // the declarations are attributes as well
    }

    /// A tree built in code binds namespaces the same way a parsed one does.
    [Fact]
    public void ProgrammaticNamespace()
    {
        XmlElement root = new XmlElement("root");
        root.DeclareNamespace("p", "urn:p");
        Assert.Equal("urn:p", root.ResolveNamespacePrefix("p"));

        // Redeclaring the same prefix replaces the binding.
        root.DeclareNamespace("p", "urn:other");
        Assert.Equal("urn:other", root.ResolveNamespacePrefix("p"));

        XmlElement child = new XmlElement("child");
        root.AppendChild(child);
        Assert.Equal("urn:other", child.ResolveNamespacePrefix("p"));
    }
}
