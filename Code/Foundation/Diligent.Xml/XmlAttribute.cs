using System;
using System.Text;

namespace Diligent.Xml;

/// A name and a value on an element.
///
/// It is a node, but not a child one: an element owns its attributes in a list of their own, so
/// an attribute never appears in the sibling chain.
public sealed class XmlAttribute : XmlNode
{
    private string m_name = string.Empty;
    private string m_prefix = string.Empty;
    private string m_localName = string.Empty;
    private string m_namespaceUri = string.Empty;
    private string m_value = string.Empty;
    private XmlElement? m_ownerElement;

    public XmlAttribute()
        : base(XmlNodeType.Attribute)
    {
    }

    public XmlAttribute(string name, string value)
        : base(XmlNodeType.Attribute)
    {
        SetName(name);
        m_value = value ?? string.Empty;
    }

    public XmlAttribute(string prefix, string localName, string namespaceUri, string value)
        : base(XmlNodeType.Attribute)
    {
        SetQualifiedName(prefix, localName, namespaceUri);
        m_value = value ?? string.Empty;
    }

    /// The name as written, prefix included.
    public string Name => m_name;

    public string Prefix => m_prefix;

    public string LocalName => m_localName;

    public string NamespaceUri => m_namespaceUri;

    public string Value => m_value;

    /// The element this belongs to. Not the parent: an attribute is not a child node.
    public XmlElement? OwnerElement => m_ownerElement;

    public void SetName(string name)
    {
        m_name = name ?? string.Empty;
        XmlLexer.SplitQualifiedName(m_name, out m_prefix, out m_localName);
    }

    public void SetQualifiedName(string prefix, string localName, string namespaceUri)
    {
        m_prefix = prefix ?? string.Empty;
        m_localName = localName ?? string.Empty;
        m_namespaceUri = namespaceUri ?? string.Empty;
        m_name = m_prefix.Length != 0 ? $"{m_prefix}:{m_localName}" : m_localName;
    }

    public void SetValue(string value) => m_value = value ?? string.Empty;

    public void SetOwnerElement(XmlElement? element) => m_ownerElement = element;

    /// True for xmlns and for xmlns:something, which bind namespaces rather than carrying data,
    /// and which the parser consumes rather than treating as ordinary attributes.
    public bool IsNamespaceDeclaration => m_name == "xmlns" || m_prefix == "xmlns";

    /// The prefix this declaration binds. Empty for the default declaration, which binds no
    /// prefix at all rather than one named "".
    public string DeclaredPrefix
    {
        get
        {
            if (m_name == "xmlns")
            {
                return string.Empty;
            }

            return m_prefix == "xmlns" ? m_localName : string.Empty;
        }
    }

    public string DeclaredNamespaceUri => IsNamespaceDeclaration ? m_value : string.Empty;

    public override void GetInnerText(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _ = output.Append(m_value);
    }

    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        _ = output.Append(m_name).Append("=\"");
        XmlEscape.EscapeAttributeValue(m_value, output);
        _ = output.Append('"');
    }
}
