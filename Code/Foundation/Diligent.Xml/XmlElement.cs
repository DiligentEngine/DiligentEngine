using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.Xml;

/// An element: a tag name, attributes, namespace declarations, and children.
///
/// The Beef OWNED its attributes and deleted them with the element, with RemoveAttributeNode the
/// one way to get one back out alive. The collector owns them here, so the distinction that
/// survives is whether the attribute keeps its owner: Remove and Clear unset it, and
/// RemoveAttributeNode hands the node back to the caller as it always did.
public sealed class XmlElement : XmlNode
{
    private readonly List<XmlAttribute> m_attributes = [];

    /// Prefix to URI, for the declarations made ON THIS element. A lookup walks up the tree, so
    /// an inner declaration shadows an outer one without either knowing.
    private readonly Dictionary<string, string> m_localNamespaces = [];

    private string m_tagName = string.Empty;
    private string m_prefix = string.Empty;
    private string m_localName = string.Empty;
    private string m_namespaceUri = string.Empty;

    public XmlElement()
        : base(XmlNodeType.Element)
    {
    }

    public XmlElement(string tagName)
        : base(XmlNodeType.Element) => SetTagName(tagName);

    public XmlElement(string prefix, string localName, string namespaceUri)
        : base(XmlNodeType.Element) => SetQualifiedName(prefix, localName, namespaceUri);

    public string TagName => m_tagName;

    public string Prefix => m_prefix;

    public string LocalName => m_localName;

    public string NamespaceUri => m_namespaceUri;

    public void SetTagName(string name)
    {
        m_tagName = name ?? string.Empty;
        XmlLexer.SplitQualifiedName(m_tagName, out m_prefix, out m_localName);
    }

    public void SetQualifiedName(string prefix, string localName, string namespaceUri)
    {
        m_prefix = prefix ?? string.Empty;
        m_localName = localName ?? string.Empty;
        m_namespaceUri = namespaceUri ?? string.Empty;
        m_tagName = m_prefix.Length != 0 ? $"{m_prefix}:{m_localName}" : m_localName;
    }

    // ---- attributes ----

    public int AttributeCount => m_attributes.Count;

    public IReadOnlyList<XmlAttribute> Attributes => m_attributes;

    public bool HasAttribute(string name) => GetAttributeNode(name) is not null;

    public bool HasAttributeNS(string namespaceUri, string localName) =>
        GetAttributeNodeNS(namespaceUri, localName) is not null;

    /// An absent attribute reads as empty. A caller that has to tell an absent attribute from an
    /// empty one asks HasAttribute.
    public string GetAttribute(string name) => GetAttributeNode(name)?.Value ?? string.Empty;

    public string GetAttributeNS(string namespaceUri, string localName) =>
        GetAttributeNodeNS(namespaceUri, localName)?.Value ?? string.Empty;

    public XmlAttribute? GetAttributeNode(string name)
    {
        foreach (XmlAttribute attribute in m_attributes)
        {
            if (attribute.Name == name)
            {
                return attribute;
            }
        }

        return null;
    }

    public XmlAttribute? GetAttributeNodeNS(string namespaceUri, string localName)
    {
        foreach (XmlAttribute attribute in m_attributes)
        {
            if (attribute.NamespaceUri == namespaceUri && attribute.LocalName == localName)
            {
                return attribute;
            }
        }

        return null;
    }

    public void SetAttribute(string name, string value)
    {
        XmlAttribute? existing = GetAttributeNode(name);
        if (existing is not null)
        {
            existing.SetValue(value);
            return;
        }

        XmlAttribute attribute = new XmlAttribute(name, value);
        attribute.SetOwnerElement(this);
        m_attributes.Add(attribute);

        // Setting xmlns or xmlns:x binds a namespace as well as storing an attribute.
        if (attribute.IsNamespaceDeclaration)
        {
            DeclareNamespace(attribute.DeclaredPrefix, attribute.DeclaredNamespaceUri);
        }
    }

    public void SetAttributeNS(string namespaceUri, string qualifiedName, string value)
    {
        XmlLexer.SplitQualifiedName(qualifiedName, out string prefix, out string localName);

        XmlAttribute? existing = GetAttributeNodeNS(namespaceUri, localName);
        if (existing is not null)
        {
            existing.SetValue(value);
            return;
        }

        XmlAttribute attribute = new XmlAttribute(prefix, localName, namespaceUri, value);
        attribute.SetOwnerElement(this);
        m_attributes.Add(attribute);
    }

    /// Replaces any attribute of the same name, which the Beef also deleted.
    public void SetAttributeNode(XmlAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        for (int i = 0; i < m_attributes.Count; i++)
        {
            if (m_attributes[i].Name == attribute.Name)
            {
                m_attributes[i].SetOwnerElement(null);
                m_attributes.RemoveAt(i);
                break;
            }
        }

        attribute.SetOwnerElement(this);
        m_attributes.Add(attribute);

        if (attribute.IsNamespaceDeclaration)
        {
            DeclareNamespace(attribute.DeclaredPrefix, attribute.DeclaredNamespaceUri);
        }
    }

    public void RemoveAttribute(string name)
    {
        for (int i = 0; i < m_attributes.Count; i++)
        {
            if (m_attributes[i].Name == name)
            {
                m_attributes[i].SetOwnerElement(null);
                m_attributes.RemoveAt(i);
                return;
            }
        }
    }

    public void RemoveAttributeNS(string namespaceUri, string localName)
    {
        for (int i = 0; i < m_attributes.Count; i++)
        {
            if (m_attributes[i].NamespaceUri == namespaceUri
                && m_attributes[i].LocalName == localName)
            {
                m_attributes[i].SetOwnerElement(null);
                m_attributes.RemoveAt(i);
                return;
            }
        }
    }

    /// Detaches the node: the caller takes it.
    public void RemoveAttributeNode(XmlAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        for (int i = 0; i < m_attributes.Count; i++)
        {
            if (m_attributes[i] == attribute)
            {
                attribute.SetOwnerElement(null);
                m_attributes.RemoveAt(i);
                return;
            }
        }
    }

    public void ClearAttributes()
    {
        foreach (XmlAttribute attribute in m_attributes)
        {
            attribute.SetOwnerElement(null);
        }

        m_attributes.Clear();
        m_localNamespaces.Clear();
    }

    // ---- namespaces ----

    public void DeclareNamespace(string prefix, string uri) =>
        m_localNamespaces[prefix ?? string.Empty] = uri ?? string.Empty;

    /// The URI a prefix is bound to, searching this element and then outwards. Empty when nothing
    /// binds it.
    public string ResolveNamespacePrefix(string prefix)
    {
        if (m_localNamespaces.TryGetValue(prefix, out string? uri))
        {
            return uri;
        }

        if (Parent is XmlElement parent)
        {
            return parent.ResolveNamespacePrefix(prefix);
        }

        // The two prefixes that are bound by the specification rather than declared.
        if (prefix == XmlNamespaces.XmlPrefix)
        {
            return XmlNamespaces.Xml;
        }

        return prefix == XmlNamespaces.XmlnsPrefix ? XmlNamespaces.Xmlns : string.Empty;
    }

    /// The prefix bound to a URI, searching this element and then outwards.
    public string ResolveNamespaceUri(string uri)
    {
        foreach (KeyValuePair<string, string> entry in m_localNamespaces)
        {
            if (entry.Value == uri)
            {
                return entry.Key;
            }
        }

        if (Parent is XmlElement parent)
        {
            return parent.ResolveNamespaceUri(uri);
        }

        if (uri == XmlNamespaces.Xml)
        {
            return XmlNamespaces.XmlPrefix;
        }

        return uri == XmlNamespaces.Xmlns ? XmlNamespaces.XmlnsPrefix : string.Empty;
    }

    // ---- child element navigation, skipping everything that is not an element ----

    public XmlElement? FirstChildElement => NextElement(FirstChild, true);

    public XmlElement? NextSiblingElement => NextElement(NextSibling, true);

    public XmlElement? LastChildElement => NextElement(LastChild, false);

    public XmlElement? PrevSiblingElement => NextElement(PrevSibling, false);

    public XmlElement? GetFirstChildElement(string tagName)
    {
        for (XmlNode? child = FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element && element.TagName == tagName)
            {
                return element;
            }
        }

        return null;
    }

    /// Direct children only. An empty tag name matches every element.
    public void GetChildElements(string tagName, List<XmlElement> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        for (XmlNode? child = FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element
                && (string.IsNullOrEmpty(tagName) || element.TagName == tagName))
            {
                results.Add(element);
            }
        }
    }

    /// The whole subtree, in document order. An empty tag name matches every element.
    public void GetDescendantElements(string tagName, List<XmlElement> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        for (XmlNode? child = FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element)
            {
                if (string.IsNullOrEmpty(tagName) || element.TagName == tagName)
                {
                    results.Add(element);
                }

                element.GetDescendantElements(tagName, results);
            }
        }
    }

    // ---- text content ----

    public void GetTextContent(StringBuilder output) => GetInnerText(output);

    /// Replaces every child with a single text node, or with nothing when the text is empty: an
    /// element with no content should have no child, not an empty one.
    public void SetTextContent(string text)
    {
        ClearChildren();
        if (!string.IsNullOrEmpty(text))
        {
            AppendChild(new XmlText(text));
        }
    }

    public override void GetInnerText(StringBuilder output)
    {
        for (XmlNode? child = FirstChild; child is not null; child = child.NextSibling)
        {
            child.GetInnerText(output);
        }
    }

    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        _ = output.Append('<').Append(m_tagName);

        foreach (XmlAttribute attribute in m_attributes)
        {
            _ = output.Append(' ');
            attribute.GetOuterXml(output);
        }

        // An element with no children writes as self closing.
        if (!HasChildren)
        {
            _ = output.Append("/>");
            return;
        }

        _ = output.Append('>');

        for (XmlNode? child = FirstChild; child is not null; child = child.NextSibling)
        {
            child.GetOuterXml(output);
        }

        _ = output.Append("</").Append(m_tagName).Append('>');
    }

    private static XmlElement? NextElement(XmlNode? start, bool forward)
    {
        for (XmlNode? node = start; node is not null;
            node = forward ? node.NextSibling : node.PrevSibling)
        {
            if (node is XmlElement element)
            {
                return element;
            }
        }

        return null;
    }
}
