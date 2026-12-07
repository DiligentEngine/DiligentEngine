using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;

namespace Diligent.Scenes.Resource;

/// Opens a scene stream in whichever encoding it turns out to be in.
///
/// The Beef's reader OWNED the serializer and, for text, the parsed document behind it, because an
/// XML serializer reads through the document and a caller that let it go would be reading freed
/// nodes. Here the serializer holds the document and the collector keeps both alive for as long as
/// the caller holds either, so this keeps no fields but the encoding it detected. The type stays,
/// rather than becoming a static call, because every caller wants both answers: the serializer to
/// read with, and which encoding it is reading.
public sealed class SceneStreamReader
{
    public SceneStreamEncoding Encoding { get; private set; } = SceneStreamEncoding.Binary;

    /// The serializer to read <paramref name="stream"/> with, or an error when it is text that
    /// will not parse.
    public Result<Serializer> Open(IStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Encoding = SceneStreamFormat.DetectEncoding(stream);

        if (Encoding == SceneStreamEncoding.Binary)
        {
            return Result<Serializer>.Ok(new BinarySerializer(stream, SerializeMode.Read));
        }

        int remaining = (int)(stream.Size() - stream.Tell());
        byte[] raw = new byte[remaining];
        if ((remaining > 0) && (stream.Read(raw) != remaining))
        {
            return Result<Serializer>.Fail(ErrorCode.Unknown);
        }

        XmlDocument document = new XmlDocument();
        if (document.Parse(System.Text.Encoding.UTF8.GetString(raw)) != XmlResult.Ok)
        {
            return Result<Serializer>.Fail(ErrorCode.InvalidArgument);
        }

        return Result<Serializer>.Ok(new XmlSerializer(document));
    }
}
