using System;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Terrain;

/// The placement source: what decides whether a candidate point grows.
public enum VegetationPlacement : byte
{
    /// Everywhere on the terrain; the slope and height rules still apply.
    Uniform,

    /// Where the terrain's painted splat layer clears the threshold.
    Splat,

    /// Where the painted vegetation mask plane has density.
    Mask,

    // Three WAS Scattered, authored instances, until the props moved to their own list on
    // the component: a prop layer is a kind of layer now rather than a placement. The
    // enumerator is RETIRED rather than reused, so every value already written still means
    // what it did.

    /// The splat share TIMES the mask density, so a mask carves a painted layer.
    SplatTimesMask = 4,
}

/// The parameters of one vegetation layer: WHERE it grows, the placement source, HOW DENSE,
/// and the per instance rules, scale, slope, height and alignment, plus the distance fade.
///
/// Plain data, hashed for cache invalidation. The scene component mirrors these fields flat,
/// the reflected inspector editing leaf fields rather than nested structs.
public struct ScatterLayer
{
    /// The base, unpainted terrain layer as a SplatLayer value: grows where NO palette layer
    /// is painted, which is the implicit base weight.
    public const uint SplatBaseLayer = 0xFFFFFFFF;

    public VegetationPlacement Placement = VegetationPlacement.Splat;

    /// Splat: the palette index, or SplatBaseLayer.
    public uint SplatLayer;

    /// Splat: the share, nought to one, below which nothing grows.
    public float SplatThreshold = 0.25f;

    /// Mask: the plane index in the mask asset.
    public uint MaskPlane;

    /// Instances per square metre, for Uniform, Splat and Mask.
    public float Density = 2.0f;
    public Float2 ScaleRange = new Float2(0.8f, 1.2f);

    /// Reject where the surface tilts more than this.
    public float MaxSlopeDegrees = 35.0f;

    /// The terrain local Y window, which is the heightfield's Y.
    public Float2 HeightRange = new Float2(-1.0e6f, 1.0e6f);

    /// Tilt each instance onto the sampled surface normal.
    public bool AlignToNormal;

    /// Metres: full density inside this.
    public float FadeStart = 40.0f;

    /// Metres: nothing beyond this.
    public float FadeEnd = 80.0f;

    /// Grass defaults OFF, casting being the most expensive thing grass can do.
    public bool CastShadows;

    /// The memory bound per set; the density scales down to fit.
    public uint MaxInstancesPerChunk = 4096;

    public ScatterLayer()
    {
    }
}

public static class VegetationLayers
{
    /// A hash of every parameter that changes the SCATTER, which is the cache invalidation key
    /// for a layer. The fade and the shadow flag are per frame draw state, so not part of it.
    ///
    /// Field by field, as the Beef hashed it: the struct's own bytes would take its padding
    /// and the draw state with them.
    public static ulong LayerScatterHash(ScatterLayer layer)
    {
        ulong h = Mix(Hashing.FnvOffsetBasis, layer.Placement);
        h = Mix(h, layer.SplatLayer);
        h = Mix(h, layer.SplatThreshold);
        h = Mix(h, layer.MaskPlane);
        h = Mix(h, layer.Density);
        h = Mix(h, layer.ScaleRange);
        h = Mix(h, layer.MaxSlopeDegrees);
        h = Mix(h, layer.HeightRange);
        h = Mix(h, layer.AlignToNormal);
        h = Mix(h, layer.MaxInstancesPerChunk);
        return h;
    }

    private static ulong Mix<T>(ulong h, T value)
        where T : unmanaged
    {
        ReadOnlySpan<T> one = new ReadOnlySpan<T>(in value);
        return Hashing.HashBytes(MemoryMarshal.AsBytes(one), h);
    }
}
