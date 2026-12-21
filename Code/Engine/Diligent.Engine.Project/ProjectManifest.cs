using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Engine.Project;

/// Reading and writing a project manifest over a file system root.
///
/// Project.xml and player.xml are the same payload, so one pair of calls serves both and the file
/// name is the only thing that differs.
public static class ProjectManifest
{
    /// Reads a manifest from `root`. NotFound when there is none.
    public static Result Load(IFileSystem root, ProjectSettings settings,
        string fileName = ProjectLayout.ManifestFile)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(settings);

        IStream? stream = root.Open(fileName, FileMode.Read);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SerializerContext context = XmlSerializerFactory()(stream, SerializeMode.Read);

        // The version envelope belongs to the generated body, so the archive goes straight over: a
        // manifest written under another version is refused there rather than here.
        ((ISerializable)settings).Serialize(context.Serializer);
        Result status = context.Serializer.Status;
        (stream as IDisposable)?.Dispose();
        return status;
    }

    /// Writes a manifest to `writable`, re-stamping the engine version as it goes.
    public static Result Save(IWritableFileSystem writable, ProjectSettings settings,
        string fileName = ProjectLayout.ManifestFile) =>
        Save(writable, settings, Project.EngineVersion.Version, fileName);

    /// Writes a manifest to `writable` stamped with `engineVersion`, an editor's other than this
    /// program's (the launcher making a project for the editor it picked).
    public static Result Save(IWritableFileSystem writable, ProjectSettings settings,
        string engineVersion, string fileName)
    {
        ArgumentNullException.ThrowIfNull(writable);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(engineVersion);

        settings.EngineVersion = engineVersion;

        MemoryStream buffer = new MemoryStream();
        SerializerContext context = XmlSerializerFactory()(buffer, SerializeMode.Write);
        ((ISerializable)settings).Serialize(context.Serializer);
        if (context.Serializer.Status.IsError)
        {
            return context.Serializer.Status;
        }

        context.Flush(buffer);
        return writable.Save(fileName, buffer.Bytes);
    }

    /// Copies `from` into `to` through the settings' own serialization: every field, so one added
    /// later cannot be missed the way a hand-kept field list missed the loading screen and the MSAA
    /// in the dist manifest.
    public static Result Copy(ProjectSettings from, ProjectSettings to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        MemoryStream buffer = new MemoryStream();
        {
            SerializerContext writer = XmlSerializerFactory()(buffer, SerializeMode.Write);
            ((ISerializable)from).Serialize(writer.Serializer);
            if (writer.Serializer.Status.IsError)
            {
                return writer.Serializer.Status;
            }

            writer.Flush(buffer);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext reader = XmlSerializerFactory()(buffer, SerializeMode.Read);
        ((ISerializable)to).Serialize(reader.Serializer);
        return reader.Serializer.Status;
    }
}
