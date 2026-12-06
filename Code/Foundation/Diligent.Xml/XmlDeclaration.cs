using System;
using System.Text;

namespace Diligent.Xml;

/// The XML declaration.
public sealed class XmlDeclaration : XmlNode
{
    private string m_version = "1.0";
    private string m_encoding = "utf-8";
    private string m_standalone = string.Empty;

    public XmlDeclaration()
        : base(XmlNodeType.Declaration)
    {
    }

    public XmlDeclaration(string version, string encoding, string standalone)
        : base(XmlNodeType.Declaration)
    {
        m_version = version ?? string.Empty;
        m_encoding = encoding ?? string.Empty;
        m_standalone = standalone ?? string.Empty;
    }

    public string Version => m_version;

    public string Encoding => m_encoding;

    public string Standalone => m_standalone;

    public void SetVersion(string version) => m_version = version ?? string.Empty;

    public void SetEncoding(string encoding) => m_encoding = encoding ?? string.Empty;

    public void SetStandalone(string standalone) => m_standalone = standalone ?? string.Empty;

    public override void GetInnerText(StringBuilder output)
    {
    }

    /// Encoding and standalone are written only when set, since an empty attribute is not the
    /// same as an absent one and a declaration with encoding="" is invalid.
    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        _ = output.Append("<?xml version=\"").Append(m_version).Append('"');

        if (m_encoding.Length != 0)
        {
            _ = output.Append(" encoding=\"").Append(m_encoding).Append('"');
        }

        if (m_standalone.Length != 0)
        {
            _ = output.Append(" standalone=\"").Append(m_standalone).Append('"');
        }

        _ = output.Append("?>");
    }
}
