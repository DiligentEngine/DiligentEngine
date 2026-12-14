using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Xml.Serialization;

/// An XML backend for the format-agnostic serializer contract: the first text one.
///
/// Layout: every field is a child element whose TAG names the kind, so "i32", "f32", "object",
/// "array", "string", "blob". A keyed field carries a name attribute; an array's elements are
/// positional and carry none. Scalars and strings hold their value as element text, and an array
/// carries its count as an attribute.
///
/// It lives outside both Core, which cannot depend on Xml, and the Xml module, which stays
/// serialization agnostic.
public sealed class XmlSerializer : Serializer
{
    private readonly XmlDocument m_document;
    private readonly List<XmlElement> m_writeStack = [];
    private readonly List<ReadScope> m_readStack = [];

    private XmlElement? m_writeCurrent;

    /// The key named for the NEXT value, if there was one.
    private string m_pendingKey = string.Empty;
    private bool m_hasPendingKey;

    /// The last Locate looked for a key, not the next element in order.
    private bool m_lastLocateKeyed;

    /// Where the first read failure happened, in words; empty until one does.
    private string m_failure = string.Empty;

    /// Write mode: builds a fresh document rooted at a single element.
    ///
    /// The Beef kept a second field for the document it OWNED in write mode, deleting it with the
    /// serializer and leaving it null in read mode. The collector owns it either way here, so
    /// there is one field and read mode simply does not create one.
    public XmlSerializer()
        : base(SerializeMode.Write)
    {
        m_document = new XmlDocument();

        XmlElement root = m_document.CreateElement("root");
        m_document.AppendChild(root);
        m_writeCurrent = root;
    }

    /// Read mode over a document the caller supplies.
    public XmlSerializer(XmlDocument source)
        : base(SerializeMode.Read)
    {
        ArgumentNullException.ThrowIfNull(source);

        m_document = source;
        PushRead(source.RootElement);
    }

    /// The written document, without a declaration: this is a payload rather than a file.
    public string GetOutput()
    {
        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.OmitDeclaration = true;
        return GetOutput(settings);
    }

    public string GetOutput(XmlWriteSettings settings)
    {
        StringBuilder output = new StringBuilder();
        m_document.WriteTo(output, settings);
        return output.ToString();
    }

    /// Typed tags and name attributes make the structure readable from the data, so a store on
    /// this backend needs no format-version field of its own.
    public override bool IsSelfDescribing => true;

    public override void Key(ReadOnlySpan<char> name)
    {
        m_pendingKey = name.ToString();
        m_hasPendingKey = true;
    }

    public override void BeginObject()
    {
        if (IsWriting)
        {
            XmlElement element = MakeElement("object");
            m_writeStack.Add(m_writeCurrent!);
            m_writeCurrent = element;
            return;
        }

        XmlElement? located = Locate();
        if (located is null)
        {
            FailRead(ErrorCode.NotFound, "no object");
            return;
        }

        PushRead(located);
    }

    public override void EndObject()
    {
        if (IsWriting)
        {
            if (m_writeStack.Count == 0)
            {
                Fail(ErrorCode.Internal);
                return;
            }

            m_writeCurrent = m_writeStack[^1];
            m_writeStack.RemoveAt(m_writeStack.Count - 1);
            return;
        }

        // The outermost scope is the document root and is not ours to leave.
        if (m_readStack.Count <= 1)
        {
            Fail(ErrorCode.Internal);
            return;
        }

        m_readStack.RemoveAt(m_readStack.Count - 1);
    }

    public override void BeginArray(ref uint count)
    {
        if (IsWriting)
        {
            XmlElement element = MakeElement("array");
            element.SetAttribute("count", count.ToString(CultureInfo.InvariantCulture));
            m_writeStack.Add(m_writeCurrent!);
            m_writeCurrent = element;
            return;
        }

        XmlElement? located = Locate();
        if (located is null)
        {
            count = 0;
            FailRead(ErrorCode.NotFound, "no array");
            return;
        }

        if (uint.TryParse(located.GetAttribute("count").AsSpan().Trim(),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsed))
        {
            count = parsed;

            // Every element an array writes is at least one child element, so a count past them
            // is a file's claim, not its contents (a reader reserves that many first).
            uint children = 0;
            for (XmlElement? child = located.FirstChildElement; child is not null;
                child = child.NextSiblingElement)
            {
                children++;
            }

            if (count > children)
            {
                count = 0;
                FailRead(ErrorCode.InvalidArgument,
                    "an array's count is more than its elements");
            }
        }
        else
        {
            count = 0;
            FailRead(ErrorCode.Internal, "no count on the array");
        }

        PushRead(located);
    }

    public override void EndArray() => EndObject();

    public override void Scalar(Span<byte> value, ScalarKind kind)
    {
        if (IsWriting)
        {
            MakeElement(ScalarTag(kind)).SetTextContent(WriteScalar(value, kind));
            return;
        }

        XmlElement? located = Locate();
        if (located is null)
        {
            FailRead(ErrorCode.NotFound, $"no {ScalarTag(kind)}");
            return;
        }

        if (!ReadScalar(value, kind, located.InnerText))
        {
            FailRead(ErrorCode.Internal, $"not a {ScalarTag(kind)}: <{located.TagName}>");
        }
    }

    public override void Text(ref string value)
    {
        if (IsWriting)
        {
            MakeElement("string").SetTextContent(value);
            return;
        }

        XmlElement? located = Locate();
        if (located is null)
        {
            FailRead(ErrorCode.NotFound, "no string");
            return;
        }

        value = located.InnerText;
    }

    /// Hex rather than base64: a blob in a text document is usually being read by a person trying
    /// to work out what went wrong, and hex is the one they can decode by eye.
    public override void Blob(Span<byte> data)
    {
        if (IsWriting)
        {
            MakeElement("blob").SetTextContent(EncodeHex(data));
            return;
        }

        XmlElement? located = Locate();
        if (located is null)
        {
            FailRead(ErrorCode.NotFound, "no blob");
            return;
        }

        if (!DecodeHex(located.InnerText, data))
        {
            Fail(ErrorCode.Internal);
        }
    }

    public override bool IsText => true;

    /// Unknown-section passthrough.
    ///
    /// XML delimits itself, so the framed region brackets are the inherited no-ops and this works
    /// on element boundaries instead: reading captures the current scope's remaining element
    /// children as text, and writing parses that text back and adopts the elements. A payload
    /// whose type this build cannot instantiate survives a load and save unchanged.
    public override bool RawRemainder(List<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        return IsWriting ? ReinjectRemainder(blob) : CaptureRemainder(blob);
    }

    /// The document under this reader is not what its file held (it did not parse, or the file
    /// was cut short): the read fails, saying why.
    public void FailDocument(string why) => FailRead(ErrorCode.InvalidArgument, why);

    public override string DescribeFailure() => m_failure;

    /// Whether the current scope still has an element under a name, searched forward from the
    /// cursor as a keyed read searches, and NOT consumed. Writing, every key is there.
    public override bool HasKey(ReadOnlySpan<char> name)
    {
        if (IsWriting)
        {
            return true;
        }

        if (m_readStack.Count == 0)
        {
            return false;
        }

        for (XmlNode? node = m_readStack[^1].Cursor; node is not null; node = node.NextSibling)
        {
            if (node is XmlElement element && name.SequenceEqual(element.GetAttribute("name")))
            {
                return true;
            }
        }

        return false;
    }

    private bool ReinjectRemainder(List<byte> blob)
    {
        if (blob.Count == 0)
        {
            return true;
        }

        // Wrapped in a synthetic root, because a fragment is not a document and the parser
        // rejects several top level elements.
        string wrapped = "<__frame__>" + Encoding.UTF8.GetString(blob.ToArray()) + "</__frame__>";

        XmlDocument scratch = new XmlDocument();
        if (scratch.Parse(wrapped) != XmlResult.Ok)
        {
            Fail(ErrorCode.Internal);
            return false;
        }

        // Reparented rather than copied: RemoveChild detaches and AppendChild adopts, which is
        // the same move the Beef made when detaching also meant taking ownership.
        XmlElement? root = scratch.RootElement;
        XmlNode? child = root?.FirstChild;
        while (child is not null)
        {
            XmlNode? next = child.NextSibling;
            if (child.NodeType == XmlNodeType.Element)
            {
                root!.RemoveChild(child);
                m_writeCurrent!.AppendChild(child);
            }

            child = next;
        }

        return true;
    }

    private bool CaptureRemainder(List<byte> blob)
    {
        if (m_readStack.Count == 0)
        {
            return false;
        }

        StringBuilder captured = new StringBuilder();
        for (XmlNode? cursor = m_readStack[^1].Cursor; cursor is not null;
            cursor = cursor.NextSibling)
        {
            if (cursor.NodeType == XmlNodeType.Element)
            {
                cursor.GetOuterXml(captured);
            }
        }

        // Fully consumed: whatever was captured must not also be read as fields.
        ReadScope top = m_readStack[^1];
        top.Cursor = null;
        m_readStack[^1] = top;

        blob.Clear();
        if (captured.Length != 0)
        {
            blob.AddRange(Encoding.UTF8.GetBytes(captured.ToString()));
        }

        return true;
    }

    // ---- write helpers ----

    private XmlElement MakeElement(string tag)
    {
        XmlElement element = m_document.CreateElement(tag);
        if (m_hasPendingKey)
        {
            element.SetAttribute("name", m_pendingKey);
            m_hasPendingKey = false;
        }

        m_writeCurrent!.AppendChild(element);
        return element;
    }

    // ---- read helpers ----

    /// Fails the read, and the FIRST failure also says where: what was wanted (by key when one
    /// was asked for), the scopes it was wanted in, and what stood there instead.
    private void FailRead(ErrorCode code, string what)
    {
        if (IsOk)
        {
            StringBuilder failure = new StringBuilder(what);

            if (m_lastLocateKeyed)
            {
                _ = failure.Append($" '{m_pendingKey}'");
            }

            _ = failure.Append(" at ");

            bool any = false;
            for (int i = 1; i < m_readStack.Count; i++)
            {
                XmlElement? element = m_readStack[i].Element;
                if (element is null)
                {
                    continue;
                }

                string name = element.GetAttribute("name");
                _ = failure.Append(any ? "/" : string.Empty)
                    .Append(name.Length == 0 ? $"<{element.TagName}>" : name);
                any = true;
            }

            if (!any)
            {
                _ = failure.Append("the top");
            }

            if (m_readStack.Count != 0)
            {
                XmlNode? node = m_readStack[^1].Cursor;
                while (node is not null && node.NodeType != XmlNodeType.Element)
                {
                    node = node.NextSibling;
                }

                if (node is XmlElement next)
                {
                    string nextName = next.GetAttribute("name");
                    _ = failure.Append($" (next there: <{next.TagName}")
                        .Append(nextName.Length == 0 ? string.Empty : $" name=\"{nextName}\"")
                        .Append(">)");
                }
                else
                {
                    _ = failure.Append(" (nothing left there)");
                }
            }

            m_failure = failure.ToString();
        }

        Fail(code);
    }

    private void PushRead(XmlElement? element) =>
        m_readStack.Add(new ReadScope { Element = element, Cursor = element?.FirstChild });

    /// Finds the element the next read takes its value from: by name when a key is pending,
    /// otherwise the next unconsumed element child.
    private XmlElement? Locate()
    {
        if (m_readStack.Count == 0)
        {
            m_hasPendingKey = false;
            return null;
        }

        ReadScope top = m_readStack[^1];
        if (top.Element is null)
        {
            m_hasPendingKey = false;
            return null;
        }

        m_lastLocateKeyed = m_hasPendingKey;

        if (m_hasPendingKey)
        {
            m_hasPendingKey = false;

            // Searched FORWARD from the cursor and consumed on a hit. Writes emit fields in order
            // so reads are in order too, and starting from the first child every time would make
            // an array of keyed objects read every element as a copy of the first one. A miss
            // leaves the cursor alone: the caller fails loudly and the scope stays readable.
            for (XmlNode? node = top.Cursor; node is not null; node = node.NextSibling)
            {
                if (node is XmlElement element && element.GetAttribute("name") == m_pendingKey)
                {
                    top.Cursor = node.NextSibling;
                    m_readStack[^1] = top;
                    return element;
                }
            }

            return null;
        }

        // Positional: the next element child, whatever it is called.
        while (top.Cursor is not null && top.Cursor.NodeType != XmlNodeType.Element)
        {
            top.Cursor = top.Cursor.NextSibling;
        }

        if (top.Cursor is null)
        {
            m_readStack[^1] = top;
            return null;
        }

        XmlElement located = (XmlElement)top.Cursor;
        top.Cursor = top.Cursor.NextSibling;
        m_readStack[^1] = top;
        return located;
    }

    // ---- scalars ----

    /// The tag names the kind, which is what makes the document readable without a schema.
    private static string ScalarTag(ScalarKind kind) => kind switch
    {
        ScalarKind.Bool => "bool",
        ScalarKind.Int8 => "i8",
        ScalarKind.UInt8 => "u8",
        ScalarKind.Int16 => "i16",
        ScalarKind.UInt16 => "u16",
        ScalarKind.Int32 => "i32",
        ScalarKind.UInt32 => "u32",
        ScalarKind.Int64 => "i64",
        ScalarKind.UInt64 => "u64",
        ScalarKind.Float32 => "f32",
        ScalarKind.Float64 => "f64",
        _ => "unknown",
    };

    /// The Beef read and wrote through a `void*` into the caller's own variable; the C# contract
    /// hands over the BYTES of that variable instead, so each kind is read out of the span and
    /// written back into it, in the machine's own order as the Beef's dereference was. Core's
    /// SchemaRecorder, the other backend that turns a scalar into text, does the same.
    private static string WriteScalar(ReadOnlySpan<byte> value, ScalarKind kind) => kind switch
    {
        ScalarKind.Bool => value[0] != 0 ? "true" : "false",
        ScalarKind.Int8 => ((sbyte)value[0]).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt8 => value[0].ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int16 => MemoryMarshal.Read<short>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt16 =>
            MemoryMarshal.Read<ushort>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int32 => MemoryMarshal.Read<int>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt32 => MemoryMarshal.Read<uint>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int64 => MemoryMarshal.Read<long>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt64 =>
            MemoryMarshal.Read<ulong>(value).ToString(CultureInfo.InvariantCulture),

        // The default, which is the SHORTEST string that round-trips: .NET has given that since
        // Core 3.0, and it is what the Beef relied on its own ToString for. Not a fixed digit
        // count: G9 would write 0.1 as 0.100000001, and this format is meant to be read and
        // edited by a person.
        ScalarKind.Float32 => MemoryMarshal.Read<float>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Float64 =>
            MemoryMarshal.Read<double>(value).ToString(CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    private static bool ReadScalar(Span<byte> value, ScalarKind kind, string rawText)
    {
        // Trimmed, because this format is meant to be edited by hand and a value someone indented
        // should still read. Anything past the number is still an error.
        ReadOnlySpan<char> text = rawText.AsSpan().Trim();

        switch (kind)
        {
            case ScalarKind.Bool:
            {
                if (text.SequenceEqual("true") || text.SequenceEqual("1"))
                {
                    value[0] = 1;
                    return true;
                }

                if (text.SequenceEqual("false") || text.SequenceEqual("0"))
                {
                    value[0] = 0;
                    return true;
                }

                return false;
            }

            case ScalarKind.Int8 or ScalarKind.Int16 or ScalarKind.Int32 or ScalarKind.Int64:
            {
                if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out long parsed))
                {
                    return false;
                }

                switch (kind)
                {
                    case ScalarKind.Int8:
                    {
                        value[0] = (byte)(sbyte)parsed;
                        break;
                    }

                    case ScalarKind.Int16:
                    {
                        MemoryMarshal.Write(value, (short)parsed);
                        break;
                    }

                    case ScalarKind.Int32:
                    {
                        MemoryMarshal.Write(value, (int)parsed);
                        break;
                    }

                    default:
                    {
                        MemoryMarshal.Write(value, parsed);
                        break;
                    }
                }

                return true;
            }

            case ScalarKind.UInt8 or ScalarKind.UInt16 or ScalarKind.UInt32 or ScalarKind.UInt64:
            {
                if (!ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out ulong parsed))
                {
                    return false;
                }

                switch (kind)
                {
                    case ScalarKind.UInt8:
                    {
                        value[0] = (byte)parsed;
                        break;
                    }

                    case ScalarKind.UInt16:
                    {
                        MemoryMarshal.Write(value, (ushort)parsed);
                        break;
                    }

                    case ScalarKind.UInt32:
                    {
                        MemoryMarshal.Write(value, (uint)parsed);
                        break;
                    }

                    default:
                    {
                        MemoryMarshal.Write(value, parsed);
                        break;
                    }
                }

                return true;
            }

            case ScalarKind.Float32:
            {
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                    out float parsed))
                {
                    return false;
                }

                MemoryMarshal.Write(value, parsed);
                return true;
            }

            case ScalarKind.Float64:
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                    out double parsed))
                {
                    return false;
                }

                MemoryMarshal.Write(value, parsed);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    // ---- hex ----

    private static string EncodeHex(ReadOnlySpan<byte> data)
    {
        const string Digits = "0123456789abcdef";

        StringBuilder output = new StringBuilder(data.Length * 2);
        foreach (byte b in data)
        {
            _ = output.Append(Digits[b >> 4]).Append(Digits[b & 0xF]);
        }

        return output.ToString();
    }

    private static bool DecodeHex(string hex, Span<byte> data)
    {
        // The length has to match exactly: a short blob would leave the tail of the destination
        // holding whatever was there before.
        if (hex.Length != data.Length * 2)
        {
            return false;
        }

        for (int i = 0; i < data.Length; i++)
        {
            int high = XmlLexer.HexDigitValue(hex[i * 2]);
            int low = XmlLexer.HexDigitValue(hex[(i * 2) + 1]);
            if (high < 0 || low < 0)
            {
                return false;
            }

            data[i] = (byte)((high << 4) | low);
        }

        return true;
    }

    /// Where a read is up to inside one element: the element itself, and the next child not yet
    /// consumed.
    ///
    /// Beef took a `ref` into the list to move the cursor; a C# List hands out copies of a struct,
    /// so Locate writes the scope back after moving it.
    private struct ReadScope
    {
        public XmlElement? Element;
        public XmlNode? Cursor;
    }
}
