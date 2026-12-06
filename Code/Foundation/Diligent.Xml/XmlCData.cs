using System;
using System.Text;

namespace Diligent.Xml;

/// A CDATA section: character data that is not scanned for markup.
///
/// It writes out verbatim rather than escaped, which is the entire point of the section.
public sealed class XmlCData : XmlNode
{
    private string m_data = string.Empty;

    public XmlCData()
        : base(XmlNodeType.CData)
    {
    }

    public XmlCData(string data)
        : base(XmlNodeType.CData) => m_data = data ?? string.Empty;

    public string Data => m_data;

    public void SetData(string data) => m_data = data ?? string.Empty;

    public void Clear() => m_data = string.Empty;

    public override void GetInnerText(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _ = output.Append(m_data);
    }

    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _ = output.Append("<![CDATA[").Append(m_data).Append("]]>");
    }
}
