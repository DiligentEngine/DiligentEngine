namespace Diligent.Xml;

/// How a document is formatted on the way out.
public struct XmlWriteSettings
{
    public bool Indent = true;
    public string IndentString = "\t";
    public string NewLine = "\n";
    public bool OmitDeclaration = false;

    /// No indentation and no line breaks at all. Everything on one line, which is what a stored
    /// document wants and a document a person reads does not.
    public bool CompactMode = false;

    public XmlWriteSettings()
    {
    }

    public static XmlWriteSettings Default => new XmlWriteSettings();
}
