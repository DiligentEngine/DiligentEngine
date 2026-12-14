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
    /// The first read of a document read for its leading elements: enough for an envelope's
    /// header, which sits in its first lines.
    public const int LeadingRead = 4096;

    private readonly XmlSerializer m_serializer;

    /// A read with a `rootElementLimit` reads the stream a piece at a time until the root's first
    /// that many elements parse, so the rest of a large file is neither read nor parsed; nought
    /// reads it whole.
    public XmlSerializerContext(IStream stream, SerializeMode mode, uint rootElementLimit = 0)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (mode == SerializeMode.Write)
        {
            m_serializer = new XmlSerializer();
            return;
        }

        XmlDocument document = new XmlDocument();

        XmlParseSettings settings = XmlParseSettings.Default;
        settings.RootElementLimit = rootElementLimit;
        long size = stream.Size();
        int total = (size > 0) ? (int)size : 0;
        bool whole = size >= 0;
        byte[] raw = new byte[total];
        int have = 0;
        XmlResult parsed = XmlResult.UnexpectedEndOfFile;
        int want = (rootElementLimit == 0) ? total : System.Math.Min(total, LeadingRead);
        while (whole)
        {
            if (want > have)
            {
                int read = stream.Read(raw.AsSpan(have, want - have));

                // A short read decodes only what ARRIVED. The Beef sized its string for what was
                // asked and had to trim it back, since the tail would otherwise be uninitialised.
                if (read < (want - have))
                {
                    have += System.Math.Max(read, 0);
                    whole = false;
                    break;
                }

                have = want;
            }

            // The bytes are decoded whole each time: a piece may end inside a character, and only
            // the last piece's tail can.
            parsed = document.Parse(Encoding.UTF8.GetString(raw, 0, have), settings);

            // A piece that parses short of the limit may still have more after it (another root,
            // say) for the whole read to check.
            if ((want >= total) || ((parsed == XmlResult.Ok) && document.StoppedAtLimit))
            {
                break;
            }

            want = (int)System.Math.Min(total, (long)want * 4);
        }

        if (!whole)
        {
            parsed = XmlResult.UnexpectedEndOfFile;
        }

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
