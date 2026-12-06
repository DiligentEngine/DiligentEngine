using System;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Xml.Serialization;

/// Holds an XML serializer and the document it works on.
///
/// A text backend cannot write straight through: it builds a document and only then knows what
/// the bytes are. This is what keeps that document alive for as long as the serializer refers to
/// it, and writes it out at the end.
public sealed class XmlSerializerContext : SerializerContext
{
    private readonly XmlSerializer m_serializer;

    public XmlSerializerContext(IStream stream, SerializeMode mode)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (mode == SerializeMode.Write)
        {
            m_serializer = new XmlSerializer();
            return;
        }

        XmlDocument document = new XmlDocument();

        long size = stream.Size();
        bool whole = size >= 0;
        string text = string.Empty;

        if (size > 0)
        {
            byte[] raw = new byte[size];
            int read = stream.Read(raw);

            // A short read decodes only what ARRIVED. The Beef sized its string for what was
            // asked and had to trim it back, since the tail would otherwise be uninitialised.
            if (read < (int)size)
            {
                whole = false;
            }

            text = Encoding.UTF8.GetString(raw, 0, read);
        }

        XmlResult parsed = whole ? document.Parse(text) : XmlResult.UnexpectedEndOfFile;

        // Built after the parse: the serializer starts its read at the document's root.
        m_serializer = new XmlSerializer(document);

        // A document that is not what its file held fails the read, saying why, so a loader never
        // takes a damaged file for an empty one and saves its defaults over it.
        if (!whole)
        {
            m_serializer.FailDocument("the file could not be read whole");
        }
        else if (parsed != XmlResult.Ok)
        {
            m_serializer.FailDocument($"the file is not well-formed XML ({parsed.Describe()})");
        }
    }

    public override Serializer Serializer => m_serializer;

    public override void Flush(IStream output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (m_serializer.Mode != SerializeMode.Write)
        {
            return;
        }

        string text = m_serializer.GetOutput();
        if (text.Length != 0)
        {
            _ = output.Write(Encoding.UTF8.GetBytes(text));
        }
    }
}
