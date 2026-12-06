using System;
using System.Text;

namespace Diligent.Xml;

/// A comment.
public sealed class XmlComment : XmlNode
{
    private string m_text = string.Empty;

    public XmlComment()
        : base(XmlNodeType.Comment)
    {
    }

    public XmlComment(string text)
        : base(XmlNodeType.Comment) => m_text = text ?? string.Empty;

    public string Text => m_text;

    public void SetText(string text) => m_text = text ?? string.Empty;

    public void Clear() => m_text = string.Empty;

    /// A comment contributes no text: it is not content, and a caller reading the text of a
    /// document should not see it.
    public override void GetInnerText(StringBuilder output)
    {
    }

    public override void GetOuterXml(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _ = output.Append("<!--").Append(m_text).Append("-->");
    }
}
