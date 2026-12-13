using System;
using Diligent.Core.Serialization;

namespace Terrain;

/// The cooked splat weights METADATA: the raster's dimensions, and nothing else.
///
/// The two pixel blobs ride sidecar streams rather than sitting in here, the way an image's
/// pixels do.
/// Version one.
[Serialized(1)]
public sealed partial class SplatWeightsSource
{
    /// The sidecar carrying the WEIGHT raster.
    public const string WeightStream = "pixels";

    /// The sidecar carrying the palette INDEX raster. Both are required: a cooked instance
    /// missing either cannot be rebuilt.
    public const string IndexStream = "indices";

    public int Width;
    public int Height;

    public static void FromWeights(SplatWeights weights, SplatWeightsSource outSource)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Width = weights.Width;
        outSource.Height = weights.Height;
    }

    /// BORROWED from the raster, which has to outlive the write.
    public static Span<byte> WeightBlob(SplatWeights weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return weights.Weights;
    }

    public static Span<byte> IndexBlob(SplatWeights weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return weights.Indices;
    }

    /// Builds the runtime raster from this metadata and the two sidecars. Inconsistent data,
    /// meaning bad dimensions or a blob that does not match them, yields an EMPTY raster
    /// rather than a malformed one.
    public SplatWeights Build(ReadOnlySpan<byte> indexBlob, ReadOnlySpan<byte> weightBlob)
    {
        if ((Width <= 0) || (Height <= 0))
        {
            return new SplatWeights();
        }

        int expected = Width * Height * (int)SplatWeights.SlotCount;
        if ((indexBlob.Length != expected) || (weightBlob.Length != expected))
        {
            return new SplatWeights();
        }

        SplatWeights weights = new SplatWeights(Width, Height);
        indexBlob.CopyTo(weights.Indices);
        weightBlob.CopyTo(weights.Weights);
        return weights;
    }
}
