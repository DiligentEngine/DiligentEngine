using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Geometry.Pipeline;

/// Keeping a mesh's tiny envelope and its binary geometry sidecar in step.
///
/// The sidecar is stamped and checked exactly like an envelope, under the SOURCE type's own version
/// scope, so a sidecar written under a different layout is REFUSED rather than read as nonsense.
public static class MeshAssetStorage
{
    /// The stream the geometry travels in, beside the envelope.
    public const string GeometryStreamName = "geometry";

    /// Writes the envelope and the sidecar together. The one writer every save path uses.
    public static Result WriteStatic(Instance instance, StaticMeshAsset asset)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(asset);

        Result envelope = instance.WriteObject(asset);
        if (!envelope.IsOk)
        {
            return envelope;
        }

        List<byte> bytes = [];
        SourceToBytes(asset.Source, StaticMeshSource.StableTypeId, StaticMeshSource.DataVersion,
            bytes);
        return instance.WriteData(GeometryStreamName, CollectionsMarshal.AsSpan(bytes));
    }

    public static Result WriteSkinned(Instance instance, SkinnedMeshAsset asset)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(asset);

        Result envelope = instance.WriteObject(asset);
        if (!envelope.IsOk)
        {
            return envelope;
        }

        List<byte> bytes = [];
        SourceToBytes(asset.Source, SkinnedMeshSource.StableTypeId, SkinnedMeshSource.DataVersion,
            bytes);
        return instance.WriteData(GeometryStreamName, CollectionsMarshal.AsSpan(bytes));
    }

    /// The sidecar's bytes on their own, for a caller that has to write the two halves SEPARATELY:
    /// an import defers both to a worker, and the envelope and the stream travel as two writes
    /// rather than one call.
    public static void StaticGeometryBytes(StaticMeshAsset asset, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(asset);

        SourceToBytes(asset.Source, StaticMeshSource.StableTypeId, StaticMeshSource.DataVersion,
            outBytes);
    }

    public static void SkinnedGeometryBytes(SkinnedMeshAsset asset, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(asset);

        SourceToBytes(asset.Source, SkinnedMeshSource.StableTypeId, SkinnedMeshSource.DataVersion,
            outBytes);
    }

    /// After reading the envelope: pulls the sidecar into the asset's source.
    ///
    /// A MISSING sidecar is a broken asset rather than an empty one, and says so: the envelope never
    /// carries geometry, so there is nothing to fall back to.
    public static Result EnsureStaticLoaded(Instance instance, StaticMeshAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return SourceFromStream(instance, asset.Source, StaticMeshSource.StableTypeId,
            StaticMeshSource.DataVersion);
    }

    public static Result EnsureSkinnedLoaded(Instance instance, SkinnedMeshAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return SourceFromStream(instance, asset.Source, SkinnedMeshSource.StableTypeId,
            SkinnedMeshSource.DataVersion);
    }

    private static void SourceToBytes(ISerializable source, ulong typeId, uint version,
        List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        MemoryStream buffer = new MemoryStream();
        BinarySerializer serializer = new BinarySerializer(buffer, SerializeMode.Write);
        VersionedPayload.Begin(serializer, typeId, version);
        source.Serialize(serializer);
        VersionedPayload.End(serializer);

        ReadOnlySpan<byte> written = buffer.Bytes;
        outBytes.Clear();
        if (!written.IsEmpty)
        {
            foreach (byte b in written)
            {
                outBytes.Add(b);
            }
        }
    }

    private static Result SourceFromStream(Instance instance, ISerializable source, ulong typeId,
        uint version)
    {
        ArgumentNullException.ThrowIfNull(instance);

        IStream? stream = instance.ReadData(GeometryStreamName);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        try
        {
            BinarySerializer serializer = new BinarySerializer(stream, SerializeMode.Read);
            VersionedPayload.Begin(serializer, typeId, version);
            source.Serialize(serializer);
            VersionedPayload.End(serializer);
            return serializer.IsPayloadOk
                ? Result.Ok
                : Result.Fail(ErrorCode.InvalidArgument);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
