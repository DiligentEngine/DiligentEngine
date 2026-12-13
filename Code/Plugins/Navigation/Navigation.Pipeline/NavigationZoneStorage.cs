using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;

namespace Navigation;

/// Keeping a zone's envelope and its baked navmesh in step.
///
/// The blob lives in a SIDECAR stream rather than inline: it is bulk, and the envelope can be
/// text. Every save path goes through here so the two never drift apart.
public static class NavigationZoneStorage
{
    /// The stream the baked navmesh travels in, beside the envelope.
    public const string NavMeshStreamName = "navmesh";

    /// Writes the envelope and the sidecar together.
    public static Result Write(Instance instance, NavigationZoneAsset asset)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(asset);

        Result written = instance.WriteObject(asset);
        if (written.IsError)
        {
            return written;
        }

        return instance.WriteData(NavMeshStreamName,
            CollectionsMarshal.AsSpan(asset.NavMeshBlob));
    }

    /// Pulls the sidecar into the asset's blob, which is what has to follow a read of the
    /// envelope.
    ///
    /// A MISSING stream is an UNBAKED zone rather than an error: the blob is left empty and the
    /// cook produces an invalid navmesh the subsystem skips.
    public static Result EnsureNavMeshLoaded(Instance instance, NavigationZoneAsset asset)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(asset);

        asset.NavMeshBlob.Clear();

        IStream? stream = instance.ReadData(NavMeshStreamName);
        if (stream == null)
        {
            // Unbaked, with no sidecar yet.
            return Result.Ok;
        }

        // RELEASED BY HAND rather than with `using`: IStream answers where System.IO.Stream
        // throws, so it is not an IDisposable itself, and only some implementations are.
        try
        {
            long size = stream.Size();
            if (size <= 0)
            {
                return Result.Ok;
            }

            byte[] bytes = new byte[size];
            if (stream.Read(bytes) != (int)size)
            {
                // A truncated sidecar.
                return ErrorCode.Internal;
            }

            asset.NavMeshBlob.AddRange(bytes);
            return Result.Ok;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
