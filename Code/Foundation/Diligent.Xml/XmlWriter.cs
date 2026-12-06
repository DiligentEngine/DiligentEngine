using System;
using System.Text;

namespace Diligent.Xml;

/// Formats a tree back into XML.
///
/// An element holding exactly one text or CDATA child is written inline, because breaking
/// &lt;name&gt;value&lt;/name&gt; across three lines adds whitespace to its content that reading
/// it back would then have to decide what to do with.
public sealed class XmlWriter
{
    private readonly StringBuilder m_output;
    private XmlWriteSettings m_settings = XmlWriteSettings.Default;
    private int m_indentLevel;

    public XmlWriter(StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);
        m_output = output;
    }

    public XmlWriter(StringBuilder output, XmlWriteSettings settings)
        : this(output) => m_settings = settings;

    public XmlWriteSettings Settings
    {
        get => m_settings;
        set => m_settings = value;
    }

    public void Clear()
    {
        _ = m_output.Clear();
        m_indentLevel = 0;
    }

    public string Output => m_output.ToString();

    public void WriteDocument(XmlDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (!m_settings.OmitDeclaration && document.Declaration is not null)
        {
            WriteDeclaration(document.Declaration);
            WriteNewLine();
        }

        for (XmlNode? child = document.FirstChild; child is not null; child = child.NextSibling)
        {
            // The declaration was already written, and never twice.
            if (child.NodeType != XmlNodeType.Declaration)
            {
                WriteNode(child);
            }
        }
    }

    public void WriteNode(XmlNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        switch (node.NodeType)
        {
            case XmlNodeType.Element:
            {
                WriteElement((XmlElement)node);
                break;
            }

            case XmlNodeType.Text:
            {
                WriteText((XmlText)node);
                break;
            }

            case XmlNodeType.CData:
            {
                WriteCData((XmlCData)node);
                break;
            }

            case XmlNodeType.Comment:
            {
                WriteComment((XmlComment)node);
                break;
            }

            case XmlNodeType.Declaration:
            {
                WriteDeclaration((XmlDeclaration)node);
                break;
            }

            case XmlNodeType.ProcessingInstruction:
            {
                WriteProcessingInstruction((XmlProcessingInstruction)node);
                break;
            }

            default:
            {
                // Attribute and Document are written by their owners.
                break;
            }
        }
    }

    public void WriteElement(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        WriteIndent();
        _ = m_output.Append('<').Append(element.TagName);

        foreach (XmlAttribute attribute in element.Attributes)
        {
            _ = m_output.Append(' ');
            WriteAttribute(attribute);
        }

        if (!element.HasChildren)
        {
            _ = m_output.Append("/>");
            return;
        }

        _ = m_output.Append('>');

        // One text or CDATA child stays on the line with its tags.
        bool simple = element.ChildCount == 1
            && (element.FirstChild!.NodeType == XmlNodeType.Text
                || element.FirstChild!.NodeType == XmlNodeType.CData);

        if (!simple && !m_settings.CompactMode)
        {
            WriteNewLine();
        }

        m_indentLevel++;

        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (simple || m_settings.CompactMode)
            {
                // Written without the indent a WriteNode would add.
                if (child is XmlText text)
                {
                    XmlEscape.EscapeText(text.Text, m_output);
                }
                else if (child is XmlCData cdata)
                {
                    _ = m_output.Append("<![CDATA[").Append(cdata.Data).Append("]]>");
                }
                else
                {
                    WriteNode(child);
                }
            }
            else
            {
                WriteNode(child);
                WriteNewLine();
            }
        }

        m_indentLevel--;

        if (!simple && !m_settings.CompactMode)
        {
            WriteIndent();
        }

        _ = m_output.Append("</").Append(element.TagName).Append('>');
    }

    public void WriteAttribute(XmlAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        _ = m_output.Append(attribute.Name).Append("=\"");
        XmlEscape.EscapeAttributeValue(attribute.Value, m_output);
        _ = m_output.Append('"');
    }

    public void WriteText(XmlText text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (!m_settings.CompactMode)
        {
            WriteIndent();
        }

        XmlEscape.EscapeText(text.Text, m_output);
    }

    public void WriteCData(XmlCData cdata)
    {
        ArgumentNullException.ThrowIfNull(cdata);

        if (!m_settings.CompactMode)
        {
            WriteIndent();
        }

        _ = m_output.Append("<![CDATA[").Append(cdata.Data).Append("]]>");
    }

    public void WriteComment(XmlComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);

        if (!m_settings.CompactMode)
        {
            WriteIndent();
        }

        _ = m_output.Append("<!--").Append(comment.Text).Append("-->");
    }

    /// Never indented: a declaration is only ever the first thing in a document.
    public void WriteDeclaration(XmlDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);

        _ = m_output.Append("<?xml version=\"").Append(declaration.Version).Append('"');

        if (declaration.Encoding.Length != 0)
        {
            _ = m_output.Append(" encoding=\"").Append(declaration.Encoding).Append('"');
        }

        if (declaration.Standalone.Length != 0)
        {
            _ = m_output.Append(" standalone=\"").Append(declaration.Standalone).Append('"');
        }

        _ = m_output.Append("?>");
    }

    public void WriteProcessingInstruction(XmlProcessingInstruction instruction)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        if (!m_settings.CompactMode)
        {
            WriteIndent();
        }

        _ = m_output.Append("<?").Append(instruction.Target);

        if (instruction.Data.Length != 0)
        {
            _ = m_output.Append(' ').Append(instruction.Data);
        }

        _ = m_output.Append("?>");
    }

    private void WriteIndent()
    {
        if (m_settings.CompactMode || !m_settings.Indent)
        {
            return;
        }

        for (int i = 0; i < m_indentLevel; i++)
        {
            _ = m_output.Append(m_settings.IndentString);
        }
    }

    private void WriteNewLine()
    {
        if (!m_settings.CompactMode)
        {
            _ = m_output.Append(m_settings.NewLine);
        }
    }
}
