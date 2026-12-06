using System;
using System.Text;

namespace Diligent.Xml;

/// Character data.
public sealed class XmlText : XmlNode
{
    private string m_text = string.Empty;

    /// Cached, because the parser asks it of every text node to decide whether the node is worth
    /// keeping, and the answer only changes when the text does.
    private bool m_isWhitespace = true;

    public XmlText()
        : base(XmlNodeType.Text)
    {
    }

    public XmlText(string text)
        : base(XmlNodeType.Text) => SetText(text);

    public string Text => m_text;

    /// True when the text is nothing but whitespace, which is what a caller ignoring formatting
    /// between elements tests.
    public bool IsWhitespace => m_isWhitespace;

    public void SetText(string text)
    {
        m_text = text ?? string.Empty;
        UpdateWhitespaceFlag();
    }

    public void AppendText(ReadOnlySpan<char> text)
    {
        m_text = string.Concat(m_text, text);
        UpdateWhitespaceFlag();
    }

    public void Clear()
    {
        m_text = string.Empty;
        m_isWhitespace = true;
    }

    public override void GetInnerText(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _ = output.Append(m_text);
    }

    public override void GetOuterXml(StringBuilder output) =>
        XmlEscape.EscapeText(m_text, output);

    private void UpdateWhitespaceFlag()
    {
        m_isWhitespace = true;
        foreach (char c in m_text)
        {
            if (!XmlLexer.IsWhitespace(c))
            {
                m_isWhitespace = false;
                break;
            }
        }
    }
}
