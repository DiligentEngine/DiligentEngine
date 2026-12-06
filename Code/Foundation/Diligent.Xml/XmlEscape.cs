using System;
using System.Text;

namespace Diligent.Xml;

/// XML escaping, shared by node serialisation and the writer.
///
/// It lives on its own so neither of those has to depend on the other. The Beef declared these
/// as free functions in a namespace scope static block; C# has no such thing, so they are a
/// static class and a call site names it.
public static class XmlEscape
{
    /// Escapes element text content: the three characters that would otherwise start markup. A
    /// quote is data inside text, so it is left alone.
    public static void EscapeText(ReadOnlySpan<char> text, StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        foreach (char c in text)
        {
            switch (c)
            {
                case '&':
                {
                    _ = output.Append("&amp;");
                    break;
                }

                case '<':
                {
                    _ = output.Append("&lt;");
                    break;
                }

                case '>':
                {
                    _ = output.Append("&gt;");
                    break;
                }

                default:
                {
                    _ = output.Append(c);
                    break;
                }
            }
        }
    }

    /// Escapes an attribute value.
    ///
    /// Both quote forms go, since the writer may use either delimiter, and the three whitespace
    /// characters become character references: an attribute value is subject to normalisation on
    /// the way back in, which would otherwise turn a tab or a newline into a space and lose it.
    public static void EscapeAttributeValue(ReadOnlySpan<char> value, StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(output);

        foreach (char c in value)
        {
            switch (c)
            {
                case '&':
                {
                    _ = output.Append("&amp;");
                    break;
                }

                case '<':
                {
                    _ = output.Append("&lt;");
                    break;
                }

                case '>':
                {
                    _ = output.Append("&gt;");
                    break;
                }

                case '"':
                {
                    _ = output.Append("&quot;");
                    break;
                }

                case '\'':
                {
                    _ = output.Append("&apos;");
                    break;
                }

                case '\r':
                {
                    _ = output.Append("&#xD;");
                    break;
                }

                case '\n':
                {
                    _ = output.Append("&#xA;");
                    break;
                }

                case '\t':
                {
                    _ = output.Append("&#x9;");
                    break;
                }

                default:
                {
                    _ = output.Append(c);
                    break;
                }
            }
        }
    }
}
