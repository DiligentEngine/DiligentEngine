using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.Xml;

/// A parsed document, and the factory for the nodes in it.
///
/// Parsing is recursive descent over a view: each step consumes a prefix and hands the rest on, so
/// the position lives in one place and nothing has to be rewound.
///
/// Parse takes a string rather than a span, where the Beef took a StringView, for one reason: the
/// line counter holds the text being parsed in a FIELD, and a C# field cannot be a span. The
/// parser itself threads `ref ReadOnlySpan&lt;char&gt;` exactly as the Beef threaded `ref
/// StringView`, and the position is still derived from what is left rather than carried.
public sealed class XmlDocument : XmlNode
{
    private const uint MaxNesting = 512;

    private XmlDeclaration? m_declaration;
    private XmlElement? m_rootElement;
    private int m_errorLine = 1;
    private int m_errorColumn = 1;
    private XmlParseSettings m_parseSettings = XmlParseSettings.Default;

    /// The text being parsed, and how far into it the nodes' lines have been counted: the parse
    /// only moves forward, so the text is counted once however many nodes ask.
    private string m_lineText = string.Empty;
    private int m_lineFrom;
    private uint m_lineAt = 1;

    /// Elements open around the one being parsed. Each level is a call (ParseElement and
    /// ParseContent), so a document nested deeper than MaxNesting is refused rather than run the
    /// stack out.
    private uint m_depth;

    /// The root's child elements parsed so far, and whether the parse stopped at the settings'
    /// RootElementLimit.
    private uint m_rootElements;
    private bool m_stopped;

    public XmlDocument()
        : base(XmlNodeType.Document)
    {
    }

    /// Tracks the declaration and the root element as children arrive, so neither has to be
    /// searched for later.
    public override void AppendChild(XmlNode child)
    {
        base.AppendChild(child);

        if (child is XmlDeclaration declaration)
        {
            m_declaration = declaration;
        }
        else if (m_rootElement is null && child is XmlElement element)
        {
            m_rootElement = element;
        }
    }

    public XmlDeclaration? Declaration => m_declaration;

    public XmlElement? RootElement => m_rootElement;

    /// Whether the last parse stopped at the settings' RootElementLimit, leaving the text after it
    /// unread.
    public bool StoppedAtLimit => m_stopped;

    // ---- parsing ----

    public XmlResult Parse(string text) => Parse(text, XmlParseSettings.Default);

    public XmlResult Parse(string text, XmlParseSettings settings)
    {
        ArgumentNullException.ThrowIfNull(text);

        ClearChildren();
        m_declaration = null;
        m_rootElement = null;
        m_parseSettings = settings;
        m_errorLine = 1;
        m_errorColumn = 1;
        m_lineText = text;
        m_lineFrom = 0;
        m_lineAt = 1;
        m_depth = 0;
        m_rootElements = 0;
        m_stopped = false;

        ReadOnlySpan<char> remaining = text;
        XmlResult result = ParseDocument(ref remaining);

        if (result != XmlResult.Ok)
        {
            // The parser threads the remaining view down by reference, so whatever is left when
            // it gives up starts AT the failure. Counting the consumed prefix once, here, is the
            // whole cost: nothing has to carry a line and column through every scanning function
            // for the case where nothing goes wrong.
            LocateOffset(text, text.Length - remaining.Length);
        }

        m_lineText = string.Empty; // the caller's text: not held past the parse
        return result;
    }

    /// Where the last failed parse gave up: line and column, both counted from ONE, as every
    /// editor and compiler reports them.
    ///
    /// Where it GAVE UP, which is just past the thing it rejected rather than at that thing's
    /// first character: a mismatched close tag is detected once its NAME has been read, so the
    /// position lands on the "&gt;" after it. The LINE is exact, which is what an editor
    /// diagnostic marks; the column points at the end of what was wrong rather than its start.
    /// Pinning it to the start would mean carrying a position through every scanning function for
    /// the sake of the case where nothing goes wrong.
    ///
    /// Both are 1 after a parse that succeeded, and after no parse at all.
    public int ErrorLine => m_errorLine;

    public int ErrorColumn => m_errorColumn;

    /// Turns an offset into a line and column by walking the text up to it.
    ///
    /// The column counts CHARACTERS as a person would count them: the Beef skipped UTF-8
    /// continuation bytes, and this skips a low surrogate, which is the same rule in the unit
    /// each language's string is made of.
    ///
    /// CRLF counts as one ending, and a lone CR counts as an ending too, so a file written on any
    /// of the three conventions reports the line a person would count; breaking on newline alone
    /// would report line 1 for everything in a CR only file, and XML treats all three as line
    /// endings.
    private void LocateOffset(string text, int offset)
    {
        int line = 1;
        int column = 1;

        // No clamp: `remaining` is always a suffix of `text`, so the offset cannot exceed its
        // length.
        for (int i = 0; i < offset; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                line++;
                column = 1;

                // A following newline belongs to this same ending.
                if (i + 1 < offset && text[i + 1] == '\n')
                {
                    i++;
                }
            }
            else if (c == '\n')
            {
                line++;
                column = 1;
            }
            else if (!char.IsLowSurrogate(c))
            {
                // Not the tail of a surrogate pair, so this begins a character.
                column++;
            }
        }

        m_errorLine = line;
        m_errorColumn = column;
    }

    /// The 1-based line `remaining` starts on, in the text being parsed. Endings count as
    /// LocateOffset counts them (CRLF, CR or LF), so a node's line and an error's agree.
    private uint LineOf(ReadOnlySpan<char> remaining)
    {
        int at = m_lineText.Length - remaining.Length;
        for (; m_lineFrom < at; m_lineFrom++)
        {
            char c = m_lineText[m_lineFrom];
            if (c == '\r')
            {
                m_lineAt++;

                // A following newline belongs to this same ending.
                if (m_lineFrom + 1 < at && m_lineText[m_lineFrom + 1] == '\n')
                {
                    m_lineFrom++;
                }
            }
            else if (c == '\n')
            {
                m_lineAt++;
            }
        }

        return m_lineAt;
    }

    // ---- writing ----

    public void WriteTo(StringBuilder output) => WriteTo(output, XmlWriteSettings.Default);

    public void WriteTo(StringBuilder output, XmlWriteSettings settings)
    {
        XmlWriter writer = new XmlWriter(output, settings);
        writer.WriteDocument(this);
    }

    /// The document as text, for a caller that wants just the one string.
    public string ToXml() => ToXml(XmlWriteSettings.Default);

    public string ToXml(XmlWriteSettings settings)
    {
        StringBuilder text = new StringBuilder();
        WriteTo(text, settings);
        return text.ToString();
    }

    // ---- factory ----
    //
    // These only construct; nothing is attached until the caller appends it.
    //
    // Instance methods that touch no instance data, which CA1822 would have made static: a node
    // is created THROUGH its document in the Beef and in every DOM, and a caller that holds a
    // document should not have to name the type to make a node for it. The day one of these has
    // to consult the document (an id table, a shared name pool), it already reads correctly at
    // every call site.
#pragma warning disable CA1822 // Mark members as static

    public XmlElement CreateElement(string name) => new XmlElement(name);

    public XmlElement CreateElement(string prefix, string localName, string namespaceUri) =>
        new XmlElement(prefix, localName, namespaceUri);

    public XmlAttribute CreateAttribute(string name) => new XmlAttribute(name, string.Empty);

    public XmlAttribute CreateAttribute(string prefix, string localName, string namespaceUri) =>
        new XmlAttribute(prefix, localName, namespaceUri, string.Empty);

    public XmlText CreateTextNode(string text) => new XmlText(text);

    public XmlCData CreateCDataSection(string data) => new XmlCData(data);

    public XmlComment CreateComment(string text) => new XmlComment(text);

    public XmlProcessingInstruction CreateProcessingInstruction(string target, string data) =>
        new XmlProcessingInstruction(target, data);

#pragma warning restore CA1822 // Mark members as static

    // ---- queries ----

    /// The root and every descendant matching a tag name. An empty name matches all.
    public void GetElementsByTagName(string name, List<XmlElement> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        if (m_rootElement is null)
        {
            return;
        }

        if (string.IsNullOrEmpty(name) || m_rootElement.TagName == name)
        {
            results.Add(m_rootElement);
        }

        m_rootElement.GetDescendantElements(name, results);
    }

    /// An empty namespace or local name matches anything in that position.
    public void GetElementsByTagNameNS(string namespaceUri, string localName,
        List<XmlElement> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        if (m_rootElement is not null)
        {
            ByTagNameNS(m_rootElement, namespaceUri, localName, results);
        }
    }

    /// The first element whose id attribute matches, in document order. Plain id, since honouring
    /// a schema's declared ID type would mean reading one.
    public XmlElement? GetElementById(string id) =>
        m_rootElement is not null ? ById(m_rootElement, id) : null;

    public override void GetInnerText(StringBuilder output) =>
        m_rootElement?.GetInnerText(output);

    public override void GetOuterXml(StringBuilder output)
    {
        XmlWriter writer = new XmlWriter(output);
        writer.WriteDocument(this);
    }

    // ---- the parser ----

    private static void Advance(ref ReadOnlySpan<char> text, int count) => text = text[count..];

    private static void SkipWhitespace(ref ReadOnlySpan<char> text) =>
        Advance(ref text, XmlLexer.GetWhitespaceLength(text));

    private static bool HasNonWhitespace(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!XmlLexer.IsWhitespace(c))
            {
                return true;
            }
        }

        return false;
    }

    /// ASCII only, deliberately: this compares against the literal "xml", and a culture aware
    /// fold would be both slower and wrong for a name that is not ASCII.
    private static bool EqualsIgnoreCaseAscii(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            char ca = a[i];
            char cb = b[i];

            if (ca is >= 'A' and <= 'Z')
            {
                ca = (char)(ca - 'A' + 'a');
            }

            if (cb is >= 'A' and <= 'Z')
            {
                cb = (char)(cb - 'A' + 'a');
            }

            if (ca != cb)
            {
                return false;
            }
        }

        return true;
    }

    private XmlResult ParseDocument(ref ReadOnlySpan<char> text)
    {
        SkipWhitespace(ref text);
        if (text.IsEmpty)
        {
            return XmlResult.NoRootElement;
        }

        if (text.StartsWith("<?xml"))
        {
            XmlResult result = ParseDeclaration(ref text);
            if (result != XmlResult.Ok)
            {
                return result;
            }

            SkipWhitespace(ref text);
        }

        // Comments and instructions before the root, and a document type declaration among them.
        XmlResult before = ParseMisc(ref text);
        if (before != XmlResult.Ok)
        {
            return before;
        }

        if (text.StartsWith("<!DOCTYPE"))
        {
            XmlResult doctype = SkipDocumentType(ref text);
            if (doctype != XmlResult.Ok)
            {
                return doctype;
            }

            SkipWhitespace(ref text);
            before = ParseMisc(ref text);
            if (before != XmlResult.Ok)
            {
                return before;
            }
        }

        if (text.IsEmpty || !text.StartsWith("<"))
        {
            return XmlResult.NoRootElement;
        }

        if (text.StartsWith("</"))
        {
            return XmlResult.TagUnexpectedClose;
        }

        XmlResult rootResult = ParseElement(ref text, this);
        if ((rootResult != XmlResult.Ok) || m_stopped)
        {
            return rootResult;
        }

        // And after it, where a second element would be a second root.
        SkipWhitespace(ref text);
        while (!text.IsEmpty)
        {
            if (text.StartsWith("<!--") || text.StartsWith("<?"))
            {
                XmlResult result = ParseMiscItem(ref text, this);
                if (result != XmlResult.Ok)
                {
                    return result;
                }

                SkipWhitespace(ref text);
            }
            else if (text.StartsWith("<"))
            {
                return XmlResult.MultipleRoots;
            }
            else
            {
                return HasNonWhitespace(text) ? XmlResult.ContentAfterRoot : XmlResult.Ok;
            }
        }

        return XmlResult.Ok;
    }

    /// Steps over a document type declaration, its internal subset included: a plist and an XHTML
    /// page open with one. Nothing in it is kept or applied, since no document read here declares
    /// entities or defaults its content depends on, so a write leaves it out. Quoted text and the
    /// bracketed subset may hold a '>' that does not end it.
    private static XmlResult SkipDocumentType(ref ReadOnlySpan<char> text)
    {
        char quote = '\0';
        int depth = 0;
        for (int i = "<!DOCTYPE".Length; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if ((c == '"') || (c == '\''))
            {
                quote = c;
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth--;
            }
            else if ((c == '>') && (depth <= 0))
            {
                text = text[(i + 1)..];
                return XmlResult.Ok;
            }
        }

        return XmlResult.UnexpectedEndOfFile;
    }

    /// Consumes comments and instructions until something else, which is not an error: the caller
    /// decides what that something else has to be.
    private XmlResult ParseMisc(ref ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            if (!text.StartsWith("<!--") && !text.StartsWith("<?"))
            {
                break;
            }

            XmlResult result = ParseMiscItem(ref text, this);
            if (result != XmlResult.Ok)
            {
                return result;
            }

            SkipWhitespace(ref text);
        }

        return XmlResult.Ok;
    }

    /// A comment or an instruction, attached to whichever node is in scope. Ignoring one still
    /// parses it, so a malformed comment is an error whether it is kept or not.
    private XmlResult ParseMiscItem(ref ReadOnlySpan<char> text, XmlNode parent)
    {
        if (text.StartsWith("<!--"))
        {
            return m_parseSettings.IgnoreComments
                ? SkipComment(ref text)
                : ParseComment(ref text, parent);
        }

        return m_parseSettings.IgnoreProcessingInstructions
            ? SkipProcessingInstruction(ref text)
            : ParseProcessingInstruction(ref text, parent);
    }

    /// Reads one "name = value" of the declaration. The keyword has already been matched.
    private static XmlResult ReadDeclarationValue(ref ReadOnlySpan<char> text, int keywordLength,
        StringBuilder output, XmlResult onError)
    {
        Advance(ref text, keywordLength);
        SkipWhitespace(ref text);

        if (text.IsEmpty || text[0] != '=')
        {
            return onError;
        }

        Advance(ref text, 1);
        SkipWhitespace(ref text);

        if (XmlLexer.ReadAttributeValue(text, out int length, output) != XmlResult.Ok)
        {
            return onError;
        }

        Advance(ref text, length);
        SkipWhitespace(ref text);
        return XmlResult.Ok;
    }

    private XmlResult ParseDeclaration(ref ReadOnlySpan<char> text)
    {
        if (!text.StartsWith("<?xml"))
        {
            return XmlResult.DeclarationInvalid;
        }

        Advance(ref text, 5);
        SkipWhitespace(ref text);

        XmlDeclaration declaration = new XmlDeclaration();
        StringBuilder value = new StringBuilder();

        // Version is required, and first.
        if (!text.StartsWith("version"))
        {
            return XmlResult.DeclarationVersion;
        }

        if (ReadDeclarationValue(ref text, 7, value, XmlResult.DeclarationVersion)
            != XmlResult.Ok)
        {
            return XmlResult.DeclarationVersion;
        }

        declaration.SetVersion(value.ToString());

        if (text.StartsWith("encoding"))
        {
            if (ReadDeclarationValue(ref text, 8, value, XmlResult.DeclarationInvalid)
                != XmlResult.Ok)
            {
                return XmlResult.DeclarationInvalid;
            }

            declaration.SetEncoding(value.ToString());
        }

        if (text.StartsWith("standalone"))
        {
            if (ReadDeclarationValue(ref text, 10, value, XmlResult.DeclarationInvalid)
                != XmlResult.Ok)
            {
                return XmlResult.DeclarationInvalid;
            }

            declaration.SetStandalone(value.ToString());
        }

        if (!text.StartsWith("?>"))
        {
            return XmlResult.DeclarationInvalid;
        }

        Advance(ref text, 2);

        // Attached only on success, so a failed parse leaves no half-built declaration. The Beef
        // deleted it on each failure path; here it is simply never attached and goes.
        AppendChild(declaration);
        return XmlResult.Ok;
    }

    private XmlResult ParseElement(ref ReadOnlySpan<char> text, XmlNode parent)
    {
        if (!text.StartsWith("<"))
        {
            return XmlResult.SyntaxError;
        }

        uint line = LineOf(text); // its "<"
        Advance(ref text, 1);

        if (XmlLexer.ReadName(text, out int nameLength, out string tagName) != XmlResult.Ok)
        {
            return XmlResult.TagInvalid;
        }

        Advance(ref text, nameLength);

        XmlElement element = new XmlElement(tagName);
        element.Line = line;

        XmlResult attributeResult = ParseAttributes(ref text, element);
        if (attributeResult != XmlResult.Ok)
        {
            return attributeResult;
        }

        SkipWhitespace(ref text);

        if (text.StartsWith("/>"))
        {
            Advance(ref text, 2);
            parent.AppendChild(element);
            return XmlResult.Ok;
        }

        if (text.IsEmpty || text[0] != '>')
        {
            return XmlResult.TagUnclosed;
        }

        Advance(ref text, 1);

        // Attached BEFORE the content is parsed, so a failure below still leaves the partial
        // subtree in the tree rather than adrift.
        parent.AppendChild(element);

        if (m_depth >= MaxNesting)
        {
            return XmlResult.NestingTooDeep;
        }

        m_depth++;
        XmlResult contentResult = ParseContent(ref text, element);
        m_depth--;

        if ((contentResult != XmlResult.Ok) || m_stopped)
        {
            return contentResult;
        }

        if (!text.StartsWith("</"))
        {
            return XmlResult.TagUnclosed;
        }

        Advance(ref text, 2);

        if (XmlLexer.ReadName(text, out int closingLength, out string closingName)
            != XmlResult.Ok)
        {
            return XmlResult.TagInvalid;
        }

        Advance(ref text, closingLength);

        if (closingName != tagName)
        {
            return XmlResult.TagMismatch;
        }

        SkipWhitespace(ref text);

        if (text.IsEmpty || text[0] != '>')
        {
            return XmlResult.TagUnclosed;
        }

        Advance(ref text, 1);
        return XmlResult.Ok;
    }

    private XmlResult ParseAttributes(ref ReadOnlySpan<char> text, XmlElement element)
    {
        // Hoisted out of the loop, as the Beef hoisted its scoped strings: the lexer clears the
        // builder and the element copies what it is given.
        StringBuilder value = new StringBuilder();

        while (true)
        {
            SkipWhitespace(ref text);

            if (text.IsEmpty)
            {
                return XmlResult.UnexpectedEndOfFile;
            }

            // The end of the open tag, either form.
            if (text[0] == '>' || text.StartsWith("/>"))
            {
                return XmlResult.Ok;
            }

            uint line = LineOf(text); // its name

            if (XmlLexer.ReadName(text, out int nameLength, out string name) != XmlResult.Ok)
            {
                return XmlResult.AttributeInvalid;
            }

            Advance(ref text, nameLength);
            SkipWhitespace(ref text);

            if (element.HasAttribute(name))
            {
                return XmlResult.AttributeDuplicate;
            }

            if (text.IsEmpty || text[0] != '=')
            {
                return XmlResult.AttributeMissingEquals;
            }

            Advance(ref text, 1);
            SkipWhitespace(ref text);

            XmlResult valueResult = XmlLexer.ReadAttributeValue(text, out int valueLength, value);
            if (valueResult != XmlResult.Ok)
            {
                return valueResult;
            }

            Advance(ref text, valueLength);
            element.SetAttribute(name, value.ToString());

            XmlAttribute? attribute = element.GetAttributeNode(name);
            if (attribute is not null)
            {
                attribute.Line = line;
            }
        }
    }

    private XmlResult ParseContent(ref ReadOnlySpan<char> text, XmlElement parent)
    {
        while (!text.IsEmpty)
        {
            // The caller consumes the closing tag, so this stops rather than eating it.
            if (text.StartsWith("</"))
            {
                return XmlResult.Ok;
            }

            XmlResult result;
            if (text.StartsWith("<![CDATA["))
            {
                result = ParseCData(ref text, parent);
            }
            else if (text.StartsWith("<!--") || text.StartsWith("<?"))
            {
                result = ParseMiscItem(ref text, parent);
            }
            else if (text.StartsWith("<"))
            {
                result = ParseElement(ref text, parent);
                if ((result == XmlResult.Ok) && !m_stopped && (parent == m_rootElement)
                    && (m_parseSettings.RootElementLimit != 0)
                    && (++m_rootElements >= m_parseSettings.RootElementLimit))
                {
                    m_stopped = true;
                }
            }
            else
            {
                result = ParseTextContent(ref text, parent);
            }

            if ((result != XmlResult.Ok) || m_stopped)
            {
                return result;
            }
        }

        // Content ran out before the closing tag did.
        return XmlResult.UnexpectedEndOfFile;
    }

    private XmlResult ParseTextContent(ref ReadOnlySpan<char> text, XmlNode parent)
    {
        StringBuilder content = new StringBuilder();
        XmlResult result = XmlLexer.ReadTextContent(text, out int length, content);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        Advance(ref text, length);

        if (content.Length == 0)
        {
            return XmlResult.Ok;
        }

        string text2 = content.ToString();

        // Whitespace between elements is layout (indentation) and goes. Whitespace that is an
        // element's whole content (`<name> </name>`, a string of spaces) is its value, and stays.
        bool wholeContent = parent.FirstChild is null && text.StartsWith("</");
        if (!m_parseSettings.PreserveWhitespace && !HasNonWhitespace(text2) && !wholeContent)
        {
            return XmlResult.Ok;
        }

        parent.AppendChild(new XmlText(text2));
        return XmlResult.Ok;
    }

    private static XmlResult ParseCData(ref ReadOnlySpan<char> text, XmlNode parent)
    {
        if (!text.StartsWith("<![CDATA["))
        {
            return XmlResult.CDataMalformed;
        }

        Advance(ref text, 9);

        StringBuilder content = new StringBuilder();
        XmlResult result = XmlLexer.ReadCDataContent(text, out int length, content);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        Advance(ref text, length);
        parent.AppendChild(new XmlCData(content.ToString()));
        return XmlResult.Ok;
    }

    private static XmlResult ParseComment(ref ReadOnlySpan<char> text, XmlNode parent)
    {
        StringBuilder content = new StringBuilder();
        XmlResult result = ReadComment(ref text, content);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        parent.AppendChild(new XmlComment(content.ToString()));
        return XmlResult.Ok;
    }

    /// Parsed and discarded rather than skipped by scanning, so an ignored comment is still
    /// checked for the "--" a comment may not contain.
    private static XmlResult SkipComment(ref ReadOnlySpan<char> text) =>
        ReadComment(ref text, new StringBuilder());

    private static XmlResult ReadComment(ref ReadOnlySpan<char> text, StringBuilder content)
    {
        if (!text.StartsWith("<!--"))
        {
            return XmlResult.CommentMalformed;
        }

        Advance(ref text, 4);

        XmlResult result = XmlLexer.ReadCommentContent(text, out int length, content);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        Advance(ref text, length);
        return XmlResult.Ok;
    }

    private static XmlResult ParseProcessingInstruction(ref ReadOnlySpan<char> text,
        XmlNode parent)
    {
        StringBuilder data = new StringBuilder();
        XmlResult result = ReadProcessingInstruction(ref text, out string target, data);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        // "<?xml" anywhere but the very front is a misplaced declaration, not an instruction that
        // happens to be called xml.
        if (EqualsIgnoreCaseAscii(target, "xml"))
        {
            return XmlResult.DeclarationPosition;
        }

        parent.AppendChild(new XmlProcessingInstruction(target, data.ToString()));
        return XmlResult.Ok;
    }

    private static XmlResult SkipProcessingInstruction(ref ReadOnlySpan<char> text) =>
        ReadProcessingInstruction(ref text, out _, new StringBuilder());

    private static XmlResult ReadProcessingInstruction(ref ReadOnlySpan<char> text,
        out string target, StringBuilder data)
    {
        target = string.Empty;

        if (!text.StartsWith("<?"))
        {
            return XmlResult.PIInvalid;
        }

        Advance(ref text, 2);

        XmlResult result = XmlLexer.ReadProcessingInstruction(text, out int length, out target,
            data);
        if (result != XmlResult.Ok)
        {
            return result;
        }

        Advance(ref text, length);
        return XmlResult.Ok;
    }

    private static void ByTagNameNS(XmlElement element, string namespaceUri, string localName,
        List<XmlElement> results)
    {
        if ((string.IsNullOrEmpty(namespaceUri) || element.NamespaceUri == namespaceUri)
            && (string.IsNullOrEmpty(localName) || element.LocalName == localName))
        {
            results.Add(element);
        }

        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement childElement)
            {
                ByTagNameNS(childElement, namespaceUri, localName, results);
            }
        }
    }

    private static XmlElement? ById(XmlElement element, string id)
    {
        if (element.GetAttribute("id") == id)
        {
            return element;
        }

        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement childElement)
            {
                XmlElement? found = ById(childElement, id);
                if (found is not null)
                {
                    return found;
                }
            }
        }

        return null;
    }
}
