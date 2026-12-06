namespace Diligent.Xml;

/// The namespaces and prefixes the specification fixes.
///
/// These are bound without being declared and cannot be rebound, which is why namespace
/// resolution falls back to them after searching the tree and finding nothing.
public static class XmlNamespaces
{
    public const string Xml = "http://www.w3.org/XML/1998/namespace";
    public const string Xmlns = "http://www.w3.org/2000/xmlns/";
    public const string XmlPrefix = "xml";
    public const string XmlnsPrefix = "xmlns";
}
