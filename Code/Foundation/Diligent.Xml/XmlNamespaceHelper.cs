using System;

namespace Diligent.Xml;

/// The rules the specification fixes about prefixes and namespace declarations.
public static class XmlNamespaceHelper
{
    public static void SplitQualifiedName(ReadOnlySpan<char> qualifiedName, out string prefix,
        out string localName) =>
        XmlLexer.SplitQualifiedName(qualifiedName, out prefix, out localName);

    /// The two prefixes nobody may redefine.
    public static bool IsReservedPrefix(ReadOnlySpan<char> prefix) =>
        prefix.SequenceEqual(XmlNamespaces.XmlPrefix)
            || prefix.SequenceEqual(XmlNamespaces.XmlnsPrefix);

    /// Whether a declaration is one the specification permits.
    ///
    /// The prefix and the URI are each reserved to the other: xml binds only to the XML
    /// namespace and that namespace binds only to xml, xmlns cannot be declared at all, and the
    /// XMLNS namespace binds to nothing.
    public static XmlResult ValidateNamespaceDeclaration(ReadOnlySpan<char> prefix,
        ReadOnlySpan<char> uri)
    {
        if (prefix.SequenceEqual(XmlNamespaces.XmlPrefix) && !uri.SequenceEqual(XmlNamespaces.Xml))
        {
            return XmlResult.PrefixReserved;
        }

        if (prefix.SequenceEqual(XmlNamespaces.XmlnsPrefix))
        {
            return XmlResult.PrefixReserved;
        }

        if (uri.SequenceEqual(XmlNamespaces.Xml)
            && !prefix.SequenceEqual(XmlNamespaces.XmlPrefix))
        {
            return XmlResult.NamespaceInvalid;
        }

        if (uri.SequenceEqual(XmlNamespaces.Xmlns))
        {
            return XmlResult.NamespaceInvalid;
        }

        return XmlResult.Ok;
    }

    /// Names beginning with "xml" in any case are reserved by the specification, so a document
    /// should not invent one.
    public static bool StartsWithXml(ReadOnlySpan<char> name)
    {
        if (name.Length < 3)
        {
            return false;
        }

        char c0 = name[0];
        char c1 = name[1];
        char c2 = name[2];
        return (c0 == 'x' || c0 == 'X')
            && (c1 == 'm' || c1 == 'M')
            && (c2 == 'l' || c2 == 'L');
    }
}
