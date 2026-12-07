using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// The scene stream's shape: its header, and the small pieces every section is built from.
///
/// ONE format: nothing was ever written in an older one, so this reads and writes the
/// current form only and refuses anything else by name. A version field stays in the
/// header so a future change has somewhere to say so.
public static class SceneStreamFormat
{
    /// A sentinel chosen so it cannot be mistaken for a length prefix.
    public const uint Magic = 0xD5C35CEE;

    public const uint Version = 3;

    /// The prefab section's tag. Referenced carries the nesting links, the sibling order
    /// and the placement flag; expanded carries the member maps and baselines.
    public const byte PrefabWireReferenced = 4;

    public const byte PrefabWireExpanded = 3;

    public static void WriteHeader(ISerializer ar)
    {
        uint magic = Magic;
        uint version = Version;
        SerializeValue(ar, "magic", ref magic);
        SerializeValue(ar, "version", ref version);
    }

    /// Reads and CHECKS the header, failing the payload when it is not this format. A
    /// stream that is not ours must stop here rather than be parsed as though it were: the
    /// next thing read would be a count, and a garbage count allocates.
    public static Result ReadHeader(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        uint magic = 0;
        SerializeValue(ar, "magic", ref magic);
        if (magic != Magic)
        {
            ar.FailPayload(ErrorCode.InvalidArgument);
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        uint version = 0;
        SerializeValue(ar, "version", ref version);
        if (version != Version)
        {
            ar.FailPayload(ErrorCode.InvalidArgument);
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return Result.Ok;
    }

    /// The first non whitespace byte says which encoding a stream is in: a text stream
    /// opens with '&lt;' and a binary one opens with the magic. Leaves the stream where it
    /// found it, so a caller can sniff and then read.
    public static SceneStreamEncoding DetectEncoding(IStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        long start = stream.Tell();
        SceneStreamEncoding encoding = SceneStreamEncoding.Binary;

        Span<byte> one = stackalloc byte[1];
        while (stream.Read(one) == 1)
        {
            byte value = one[0];
            if ((value == (byte)' ') || (value == (byte)'\t') || (value == (byte)'\r')
                || (value == (byte)'\n'))
            {
                continue;
            }

            encoding = (value == (byte)'<') ? SceneStreamEncoding.Text : SceneStreamEncoding.Binary;
            break;
        }

        _ = stream.Seek(start, System.IO.SeekOrigin.Begin);
        return encoding;
    }

    public static void SerializeTransform(ISerializer ar, ref Transform transform)
    {
        SerializeValue(ar, "position", ref transform.Position);
        SerializeValue(ar, "rotation", ref transform.Rotation);
        SerializeValue(ar, "scale", ref transform.Scale);
    }

    /// A pre order subtree walk: parents before children, siblings in list order.
    public static void CollectSubtree(Scene scene, EntityHandle root, List<EntityHandle> outEntities)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outEntities);

        List<EntityHandle> stack = [root];

        while (stack.Count != 0)
        {
            EntityHandle entity = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            outEntities.Add(entity);

            // Pushed REVERSED so they pop in list order.
            List<EntityHandle> children = [];
            EntityHandle child = scene.GetFirstChild(entity);
            while (child.IsAssigned)
            {
                children.Add(child);
                child = scene.GetNextSibling(child);
            }

            for (int i = children.Count - 1; i >= 0; i--)
            {
                stack.Add(children[i]);
            }
        }
    }

    /// One component's bytes, always through the BINARY backend.
    ///
    /// A baseline capture and a save time diff both compare bytes, so both have to be
    /// produced the same way whatever the surrounding stream is encoded as.
    public static void ComponentToBlob(ComponentManagerBase manager, EntityHandle owner,
        List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(outBlob);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        manager.WriteComponent(ar, owner);

        outBlob.Clear();
        outBlob.AddRange(buffer.Bytes);
    }

    public static void ComponentFromBlob(ComponentManagerBase manager, EntityHandle owner,
        ReadOnlySpan<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(manager);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        _ = buffer.Write(blob);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        manager.ReadComponent(ar, owner);
    }

    /// The same call with the blob in a list, which is how every record holds one.
    public static void ComponentFromBlob(ComponentManagerBase manager, EntityHandle owner,
        List<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        ComponentFromBlob(manager, owner, CollectionsMarshal.AsSpan(blob));
    }

    /// The Beef compared the two byte by byte. A span comparison is the same answer and the
    /// runtime's own, vectorised rather than one branch per byte.
    public static bool BlobsEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => a.SequenceEqual(b);

    public static bool BlobsEqual(List<byte> a, List<byte> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return BlobsEqual(CollectionsMarshal.AsSpan(a), CollectionsMarshal.AsSpan(b));
    }
}
