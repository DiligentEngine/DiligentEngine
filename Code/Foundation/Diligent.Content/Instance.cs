namespace Diligent.Content;

using System;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.VFS;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using Path = Diligent.Core.IO.Path;

/// One stored unit: an identity, a primary object, and any number of named data streams.
///
/// The envelope holds the identity and the object. Heavy blobs live in sidecar files beside it, so
/// loading an instance's metadata does not drag its payload in with it.
///
/// Held by the database. The name IS the filename, which is why renaming moves files and why the
/// envelope does not store it.
public sealed class Instance
{
    private readonly ContentDatabase m_database;

    /// Reads of one instance run in parallel (a cook's builders share a skeleton or a material): a
    /// read that learns a different source name records it under this, and only then.
    private readonly object m_sourceLock = new object();

    private Group m_group;
    private string m_name;

    /// SourceName, once known: from the scan's header, a write, or a read of the object.
    private string m_source = string.Empty;
    private bool m_sourceKnown;

    internal Instance(ContentDatabase database, Group group, Guid id, string name, string typeName)
    {
        m_database = database;
        m_group = group;
        Id = id;
        m_name = name;
        TypeName = typeName;
    }

    public Guid Id { get; }

    public string Name => m_name;

    /// The qualified name of the primary object's type, as stored.
    ///
    /// One qualified name rather than a namespace and a name apart: the reflection gives one, and
    /// splitting it at the last dot would be inventing a boundary the language does not draw.
    public string TypeName { get; }

    public Group OwningGroup => m_group;

    /// The file this instance's object was made from, when it names one
    /// (ISerializable.SourceName: an asset's copy under the sources), so finding the assets made
    /// from a file reads no payload. A self-describing envelope carries it in its header from the
    /// write that put it there, and the scan reads it with the type; for an envelope written
    /// before that, or a binary one, the object is read once, here, and the name kept until a
    /// write or a read changes it.
    public string SourceName
    {
        get
        {
            if (!m_sourceKnown)
            {
                // Records the name when it reads; an unreadable object names none.
                _ = ReadObject();
                lock (m_sourceLock)
                {
                    m_sourceKnown = true;
                }
            }

            return m_source;
        }
    }

    /// "group/path/name", mount relative and without the extension.
    public string GetPath()
    {
        string folder = m_group.GetPath();
        return folder.Length == 0 ? m_name : Path.Join(folder, m_name);
    }

    // ---- reading ----

    /// Reads the primary object, constructing its type from the stored name. Null when the type is
    /// not registered in this build, or on any read failure.
    public ISerializable? ReadObject()
    {
        IStream? stream = m_database.Mount.Open(EnvelopePath(), FileMode.Read);
        if (stream is null)
        {
            return null;
        }

        try
        {
            // Buffered: a binary envelope reads field by field, and a mount's stream need not
            // buffer at all (a native file's buffers 4 KB at a time).
            BufferedStream buffered = new BufferedStream(stream, 64 * 1024);
            StringBuilder error = new StringBuilder();
            ISerializable? instance = ReadEnvelope(buffered, false, error);

            // Said, or a type this build lacks looks like a missing asset to whoever asked.
            if ((instance is null) && (error.Length > 0))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Content: {Name} ({TypeName}, {Id}) did not read: {error}");
            }

            // The object names its source as it stands on disk: keep that, whatever the header
            // said. Most reads find the name already known and change nothing, so parallel reads
            // write nothing; a changed name is recorded under the lock.
            if (instance is not null)
            {
                string named = instance.SourceName();
                lock (m_sourceLock)
                {
                    if (!m_sourceKnown || m_source != named)
                    {
                        m_source = named;
                        m_sourceKnown = true;
                    }
                }
            }

            return instance;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// Reads an envelope an AUTHOR supplied (an agent's edit of the stored text) the way
    /// ReadObject reads the stored one, so what it accepts is exactly what a load accepts: its
    /// header must name THIS instance, its guid and its type, and its payload must read under
    /// this build's version. Null with the reason in <paramref name="outError"/>.
    public ISerializable? ReadObjectFrom(IStream stream, StringBuilder outError) =>
        ReadEnvelope(stream, true, outError);

    /// Opens a named data stream, or null if there is none. THE CALLER disposes the stream.
    ///
    /// The text suffix is probed first and the binary one second, so a stream reads whichever way
    /// it was written. A name that is not a stream name (Sidecars.IsStreamName) reads nothing.
    public IStream? ReadData(string streamName)
    {
        if (!Sidecars.IsStreamName(streamName))
        {
            return null;
        }

        return m_database.Mount.Open(DataPath(streamName, StreamEncoding.Text), FileMode.Read)
            ?? m_database.Mount.Open(DataPath(streamName, StreamEncoding.Binary), FileMode.Read);
    }

    /// The raw envelope, for a caller that wants to fingerprint the stored bytes rather than the
    /// object they decode to. THE CALLER disposes the stream.
    public IStream? OpenEnvelope() => m_database.Mount.Open(EnvelopePath(), FileMode.Read);

    /// The envelope's size and last write, without reading it: the cook keeps what it learnt from
    /// an envelope while these hold. False on a mount that cannot say (a pak) or with no envelope
    /// written.
    public bool StatEnvelope(out FileStatInfo info)
    {
        info = default;
        return m_database.Mount is IStatFileSystem stat && stat.Stat(EnvelopePath(), out info);
    }

    /// A data stream's sidecar's size and last write, the one ReadData would open; false when the
    /// stream is absent or the mount cannot say.
    public bool StatData(string streamName, out FileStatInfo info)
    {
        info = default;

        if (m_database.Mount is not IStatFileSystem stat || !Sidecars.IsStreamName(streamName))
        {
            return false;
        }

        // The text sidecar first, as ReadData probes.
        return stat.Stat(DataPath(streamName, StreamEncoding.Text), out info)
            || stat.Stat(DataPath(streamName, StreamEncoding.Binary), out info);
    }

    // ---- writing ----

    /// Writes the primary object into the envelope, replacing whatever was there.
    public Result WriteObject(ISerializable instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (m_database.Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        MemoryStream buffer = new MemoryStream();
        SerializerContext? context = m_database.CreateSerializer(buffer, SerializeMode.Write);
        if (context is null)
        {
            return ErrorCode.Internal;
        }

        Serializer archive = context.Serializer;

        Guid id = Id;
        archive.Key("guid");
        archive.GuidValue(ref id);

        string typeName = TypeName;
        archive.Key("typeName");
        archive.Text(ref typeName);

        // The source file the object names, in a self-describing header only: a positional one
        // keeps its layout, and cooked data names no sources. The scan reads it with the type.
        string source = instance.SourceName();
        if (archive.IsSelfDescribing)
        {
            archive.Key("source");
            archive.Text(ref source);
        }

        VersionedPayload.Begin(archive, TypeId.Of(TypeName), 0);
        archive.Key("payload");
        archive.BeginObject();
        instance.Serialize(archive);
        archive.EndObject();
        VersionedPayload.End(archive);

        if (!archive.IsOk)
        {
            return ErrorCode.Internal;
        }

        // A text backend has built a document and only now has bytes.
        context.Flush(buffer);

        Result saved = writable.Save(EnvelopePath(), buffer.Bytes);
        if (saved.IsOk)
        {
            SetSourceName(source);
        }

        return saved;
    }

    /// Writes a named data stream, and removes the sibling under the other suffix so a stream
    /// never exists as both at once. That is also how a stream migrates when its encoding changes.
    /// InvalidArgument for a name with a dot or a separator, whose file another instance could own
    /// (Sidecars.IsStreamName).
    public Result WriteData(string streamName, ReadOnlySpan<byte> data,
        StreamEncoding encoding = StreamEncoding.Binary)
    {
        if (!Sidecars.IsStreamName(streamName))
        {
            return ErrorCode.InvalidArgument;
        }

        if (m_database.Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        Result saved = writable.Save(DataPath(streamName, encoding), data);
        if (saved.IsError)
        {
            return saved;
        }

        string other = DataPath(streamName,
            encoding == StreamEncoding.Text ? StreamEncoding.Binary : StreamEncoding.Text);

        if (m_database.Mount.Exists(other))
        {
            _ = writable.Delete(other);
        }

        return Result.Ok;
    }

    /// Removes a named data stream. Idempotent: an absent stream is not an error, since a re-cook
    /// that no longer produces one has to be able to clear a stale sidecar. InvalidArgument for a
    /// name that is not a stream name.
    public Result DeleteData(string streamName)
    {
        if (!Sidecars.IsStreamName(streamName))
        {
            return ErrorCode.InvalidArgument;
        }

        if (m_database.Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        // Both suffixes, since a stream written one way may be being cleared by a build that
        // would have written it the other.
        foreach (StreamEncoding encoding in new[] { StreamEncoding.Binary, StreamEncoding.Text })
        {
            string path = DataPath(streamName, encoding);
            if (m_database.Mount.Exists(path))
            {
                _ = writable.Delete(path);
            }
        }

        return Result.Ok;
    }

    // ---- storage layout ----

    /// "&lt;path&gt;.&lt;extension&gt;"
    public string EnvelopePath() => $"{GetPath()}.{m_database.Extension}";

    /// "&lt;path&gt;.&lt;stream&gt;.bin" or ".data"; the stream name has no dot.
    public string DataPath(string streamName, StreamEncoding encoding) =>
        GetPath() + '.' + streamName
            + (encoding == StreamEncoding.Text ? Sidecars.TextSuffix : Sidecars.BinarySuffix);

    /// Renaming moves files, so the database sets this only after the move succeeded.
    internal void SetName(string name) => m_name = name;

    internal void SetGroup(Group group) => m_group = group;

    /// What the scan or a write knows the source file to be.
    internal void SetSourceName(string name)
    {
        m_source = name;
        m_sourceKnown = true;
    }

    /// The header no longer names a source: the name is read from the object on next asking.
    internal void ForgetSourceName()
    {
        m_source = string.Empty;
        m_sourceKnown = false;
    }

    /// Reads the two header fields every envelope starts with. A type that moved is answered by
    /// its current name (SerializableRenames), so an asset saved before the move is found as that
    /// type and read; its payload's former id is accepted by the version envelope the same way.
    internal static bool ReadHeader(Serializer archive, out Guid id, out string typeName)
    {
        id = default;
        typeName = string.Empty;

        archive.Key("guid");
        archive.GuidValue(ref id);
        archive.Key("typeName");
        archive.Text(ref typeName);

        if (SerializableRenames.TryCurrentName(typeName, out string? current))
        {
            typeName = current;
        }

        return archive.IsOk;
    }

    /// Reads the header's source file when the header names one (a self-describing envelope
    /// written since it carried one), after the type. False for one that does not, a binary
    /// envelope among them.
    internal static bool ReadSource(Serializer archive, out string source)
    {
        source = string.Empty;

        if (!archive.IsSelfDescribing || !archive.HasKey("source"))
        {
            return false;
        }

        archive.Key("source");
        archive.Text(ref source);
        return archive.IsOk;
    }

    private ISerializable? ReadEnvelope(IStream stream, bool checkIdentity, StringBuilder outError)
    {
        SerializerContext? context = m_database.CreateSerializer(stream, SerializeMode.Read);
        if (context is null)
        {
            _ = outError.Append("the text did not open as an envelope");
            return null;
        }

        Serializer archive = context.Serializer;

        if (!ReadHeader(archive, out Guid id, out string storedType))
        {
            _ = outError.Append("no envelope header (guid, typeName)");
            return null;
        }

        if (checkIdentity && id != Id)
        {
            _ = outError.Append($"the envelope's guid {id} is not this asset's ({Id})");
            return null;
        }

        if (checkIdentity && storedType != TypeName)
        {
            _ = outError.Append(
                $"the envelope's typeName '{storedType}' is not this asset's ('{TypeName}')");
            return null;
        }

        // The header's source file, when it names one: the object names it again once read, so it
        // is passed over here.
        _ = ReadSource(archive, out _);

        ISerializable? instance = m_database.Serializables.Create(TypeId.Of(TypeName));
        if (instance is null)
        {
            _ = outError.Append($"the type '{TypeName}' is not registered in this build");
            return null;
        }

        // Read under the STORED version scope, so a migration branch inside Serialize sees the
        // version the envelope was written with rather than this build's. A refused payload is not
        // read: it is in another layout, and reading it as this one only walks garbage.
        VersionedPayload.Begin(archive, TypeId.Of(TypeName), 0);

        if (archive.IsOk)
        {
            archive.Key("payload");
            archive.BeginObject();
            instance.Serialize(archive);
            archive.EndObject();
        }

        VersionedPayload.End(archive);

        if (!archive.IsOk)
        {
            _ = outError.Append(
                "the payload did not read: a missing or misspelled key, a value of the wrong kind, or dataVersions other than this build's");

            string place = archive.DescribeFailure();
            if (place.Length != 0)
            {
                _ = outError.Append($" - {place}");
            }

            return null;
        }

        return instance;
    }
}
