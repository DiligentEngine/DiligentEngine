namespace Diligent.Xml;

/// The outcome of a parse or a lex.
///
/// Ok is success and every other value names one specific failure, coded as a FourCC so
/// a value seen in a log or a debugger reads as itself. Nothing here throws: every XML
/// operation answers with one of these.
///
/// The codes are the Beef's, value for value: they travel in logs and in saved reports.
public enum XmlResult : uint
{
    Ok = 0,
    SyntaxError = 0x53594E54,  // 'SYNT'
    UnexpectedEndOfFile = 0x554E4546,  // 'UNEF'
    TagMismatch = 0x54414D53,  // 'TAMS'
    TagInvalid = 0x54414956,  // 'TAIV'
    TagUnclosed = 0x5441554E,  // 'TAUN'
    TagUnexpectedClose = 0x54415543,  // 'TAUC'
    NameEmpty = 0x4E4D454D,  // 'NMEM'
    NameIllegalChar = 0x4E4D4943,  // 'NMIC'
    NameReservedPrefix = 0x4E4D5250,  // 'NMRP'
    AttributeDuplicate = 0x41544450,  // 'ATDP'
    AttributeInvalid = 0x41544956,  // 'ATIV'
    AttributeValueInvalid = 0x41565649,  // 'AVVI'
    AttributeMissingEquals = 0x41544D45,  // 'ATME'
    AttributeMissingQuote = 0x41544D51,  // 'ATMQ'
    EntityUnknown = 0x454E554B,  // 'ENUK'
    EntityMalformed = 0x454E4D46,  // 'ENMF'
    CharRefInvalid = 0x43524956,  // 'CRIV'
    CharRefOutOfRange = 0x43524F52,  // 'CROR'
    CDataMalformed = 0x43444D46,  // 'CDMF'
    CDataUnclosed = 0x4344554E,  // 'CDUN'
    CommentMalformed = 0x434D4D46,  // 'CMMF'
    CommentUnclosed = 0x434D554E,  // 'CMUN'
    CommentIllegalSequence = 0x434D4953,  // 'CMIS'
    PIInvalid = 0x50494956,  // 'PIIV'
    PIUnclosed = 0x5049554E,  // 'PIUN'
    DeclarationInvalid = 0x4443494E,  // 'DCIN'
    DeclarationPosition = 0x44435053,  // 'DCPS'
    DeclarationVersion = 0x44435652,  // 'DCVR'
    NamespaceUndeclared = 0x4E53554E,  // 'NSUN'
    NamespaceInvalid = 0x4E534956,  // 'NSIV'
    PrefixReserved = 0x50465253,  // 'PFRS'
    NamespaceDefaultUndeclare = 0x4E534455,  // 'NSDU'
    MultipleRoots = 0x4D554C54,  // 'MULT'
    ContentBeforeRoot = 0x43425254,  // 'CBRT'
    ContentAfterRoot = 0x43415254,  // 'CART'
    NoRootElement = 0x4E4F5254,  // 'NORT'
    NestingTooDeep = 0x4E455354,  // 'NEST'
    EncodingUnsupported = 0x454E5553,  // 'ENUS'
    EncodingInvalidUtf8 = 0x454E5538,  // 'ENU8'
}

/// The text for a result, which the Beef declared as a property on the enum itself. C#
/// cannot put one there, so it is an extension method and a call site reads the same.
public static class XmlResultExtensions
{
    public static bool IsOk(this XmlResult result) => result == XmlResult.Ok;

    public static bool IsError(this XmlResult result) => result != XmlResult.Ok;

    public static string Describe(this XmlResult result) => result switch
    {
        XmlResult.Ok => "Operation completed successfully",
        XmlResult.SyntaxError => "Syntax error",
        XmlResult.UnexpectedEndOfFile => "Unexpected end of file",
        XmlResult.TagMismatch => "Opening and closing tags do not match",
        XmlResult.TagInvalid => "Tag name is invalid",
        XmlResult.TagUnclosed => "Tag is not closed",
        XmlResult.TagUnexpectedClose => "Unexpected closing tag",
        XmlResult.NameEmpty => "No name found where one was expected",
        XmlResult.NameIllegalChar => "Name contains an illegal character",
        XmlResult.NameReservedPrefix => "Name starts with reserved prefix",
        XmlResult.AttributeDuplicate => "Duplicate attribute in element",
        XmlResult.AttributeInvalid => "Attribute name is invalid",
        XmlResult.AttributeValueInvalid => "Attribute value is invalid",
        XmlResult.AttributeMissingEquals => "Missing equals sign in attribute",
        XmlResult.AttributeMissingQuote => "Missing quote in attribute value",
        XmlResult.EntityUnknown => "Unknown entity reference",
        XmlResult.EntityMalformed => "Entity reference is malformed",
        XmlResult.CharRefInvalid => "Character reference is invalid",
        XmlResult.CharRefOutOfRange => "Character reference value is out of range",
        XmlResult.CDataMalformed => "CDATA section is malformed",
        XmlResult.CDataUnclosed => "CDATA section is not closed",
        XmlResult.CommentMalformed => "Comment is malformed",
        XmlResult.CommentUnclosed => "Comment is not closed",
        XmlResult.CommentIllegalSequence => "Comment contains illegal sequence (--)",
        XmlResult.PIInvalid => "Processing instruction is invalid",
        XmlResult.PIUnclosed => "Processing instruction is not closed",
        XmlResult.DeclarationInvalid => "XML declaration is invalid",
        XmlResult.DeclarationPosition => "XML declaration in wrong position",
        XmlResult.DeclarationVersion => "Version attribute is missing or invalid",
        XmlResult.NamespaceUndeclared => "Namespace prefix is undeclared",
        XmlResult.NamespaceInvalid => "Namespace declaration is invalid",
        XmlResult.PrefixReserved => "Prefix is reserved (xml, xmlns)",
        XmlResult.NamespaceDefaultUndeclare => "Cannot undeclare default namespace",
        XmlResult.MultipleRoots => "Document has multiple root elements",
        XmlResult.ContentBeforeRoot => "Content before root element",
        XmlResult.ContentAfterRoot => "Content after root element",
        XmlResult.NoRootElement => "Document has no root element",
        XmlResult.NestingTooDeep => "Elements are nested too deep",
        XmlResult.EncodingUnsupported => "Encoding is not supported",
        XmlResult.EncodingInvalidUtf8 => "Invalid UTF-8 sequence",

        // The Beef's switch had no fallback, since it covered every case the enum declares; C#
        // needs one because the underlying type carries values the enum does not name. A member
        // added without its text lands here, which XmlResultTests is the tripwire for.
        _ => "Unknown result",
    };
}
