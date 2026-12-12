using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;

using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Editor.Project;

/// One versioned serializable root as an XML file on a mount: the manifest's shape, for the export
/// presets, the templates and the export roots. A file written under another data version is
/// refused by the payload envelope rather than guessed at.
public static class XmlDocumentFile
{
    /// NotFound when the file is absent.
    public static Result Load(IFileSystem root, ISerializable document, string fileName)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(document);
        IStream? stream = root.Open(fileName, FileMode.Read);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SerializerContext context = XmlSerializerFactory()(stream, SerializeMode.Read);
        document.Serialize(context.Serializer);
        Result status = context.Serializer.Status;
        (stream as IDisposable)?.Dispose();
        return status;
    }

    public static Result Save(IWritableFileSystem writable, ISerializable document, string fileName)
    {
        ArgumentNullException.ThrowIfNull(writable);
        ArgumentNullException.ThrowIfNull(document);
        MemoryStream buffer = new MemoryStream();
        SerializerContext context = XmlSerializerFactory()(buffer, SerializeMode.Write);
        document.Serialize(context.Serializer);
        if (context.Serializer.Status.IsError)
        {
            return context.Serializer.Status;
        }

        context.Flush(buffer);
        return writable.Save(fileName, buffer.Bytes);
    }
}
