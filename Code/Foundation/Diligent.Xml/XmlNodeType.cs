namespace Diligent.Xml;

/// What kind of node this is.
public enum XmlNodeType : byte
{
    Document,
    Element,
    Attribute,
    Text,
    CData,
    Comment,
    Declaration,
    ProcessingInstruction,
}
