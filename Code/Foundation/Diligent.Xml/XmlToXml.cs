using System.Text;

namespace Diligent.Xml;

/// Serialising one element, without a document around it.
///
/// The Beef put ToXml in a nameless static, a free function; C# has no free functions, so it
/// lives on a static class a caller brings in with `using static`, as Core's Math does.
public static class XmlFragment
{
    /// Writes an element and its subtree. No declaration, since a fragment is not a document and
    /// should not claim to be one.
    public static void ToXml(XmlElement element, StringBuilder output, bool compact = false)
    {
        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = compact;

        XmlWriter writer = new XmlWriter(output, settings);
        writer.WriteElement(element);
    }

    /// The same, for a caller that wants just the string.
    public static string ToXml(XmlElement element, bool compact = false)
    {
        StringBuilder output = new StringBuilder();
        ToXml(element, output, compact);
        return output.ToString();
    }
}
