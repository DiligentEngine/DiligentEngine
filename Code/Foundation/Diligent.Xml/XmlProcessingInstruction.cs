using System;
using System.Text;

namespace Diligent.Xml;

/// A processing instruction: a target and an opaque payload for whatever handles it.
public sealed class XmlProcessingInstruction : XmlNode
{
    private string m_target = string.Empty;
    private string m_data = string.Empty;

    public XmlProcessingInstruction()
        : base(XmlNodeType.ProcessingInstruction)
    {
    }

    public XmlProcessingInstruction(string target, string data)
        : base(XmlNodeType.ProcessingInstruction)
    {
        m_target = target ?? string.Empty;
        m_data = data ?? string.Empty;
    }

    public string Target => m_target;

    public string Data => m_data;

    public void SetTarget(string target) => m_target = target ?? string.Empty;

    public void SetData(string data) => m_data = data ?? string.Empty;

    public override void GetInnerText(StringBuilder output)
    {
    }

    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        _ = output.Append("<?").Append(m_target);

        if (m_data.Length != 0)
        {
            _ = output.Append(' ').Append(m_data);
        }

        _ = output.Append("?>");
    }
}
