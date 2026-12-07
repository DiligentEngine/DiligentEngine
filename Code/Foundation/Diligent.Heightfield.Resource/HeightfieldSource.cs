using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Heightfield.Resource;

/// The cooked heightfield METADATA: the grid's parameters, and nothing else.
///
/// The samples are NOT here. They ride the sidecar stream this names, the way an image's
/// pixels do: a database browsing a hundred terrains wants a hundred headers, not a hundred
/// megabytes of grid.
/// A payload written under any other version is refused rather than guessed at.
///
/// Version two, 2026-09-23, added the holes stream beside the heights. Every cooked
/// heightfield carries BOTH, which is the one layout rule: a version one product is refused
/// and re-cooked rather than migrated, an absent plane being indistinguishable from a solid
/// one only until someone cuts a hole.
[Serialized(2)]
public sealed partial class HeightfieldSource
{
    /// The sidecar stream carrying the raw samples.
    public const string HeightStream = "heights";

    /// The per sample hole plane, one byte per sample with nought solid and 255 cut, ALWAYS
    /// written beside the heights: an all zero plane is the common file, and one layout is
    /// cheaper to reason about than an optional one.
    public const string HoleStream = "holes";

    public int Size;
    public Float2 WorldSize = new Float2(0.0f, 0.0f);
    public float MinY;
    public float MaxY;

    /// Captures a runtime grid's METADATA, which is the cooking half. The samples are
    /// written separately, from HeightBlob.
    public static void FromHeightfield(Heightfield field, HeightfieldSource outSource)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Size = field.Size;
        outSource.WorldSize = field.WorldSize;
        outSource.MinY = field.MinY;
        outSource.MaxY = field.MaxY;
    }

    /// A grid's samples as raw bytes, to be written to the sidecar stream. BORROWED from the
    /// grid, which has to outlive the write.
    ///
    /// The Beef cast the sample pointer and multiplied by the stride; this is
    /// MemoryMarshal.AsBytes, which is the framework's own name for the same reinterpret and
    /// cannot disagree with itself about the width.
    public static Span<byte> HeightBlob(Heightfield field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return MemoryMarshal.AsBytes(field.Samples);
    }

    /// A grid's hole plane as raw bytes, to be written to its own sidecar stream. BORROWED
    /// from the grid, which has to outlive the write.
    public static Span<byte> HoleBlob(Heightfield field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Holes;
    }

    /// Builds the runtime grid from this metadata and the two sidecar streams.
    ///
    /// An inconsistent cook, meaning an illegal size, a height blob whose length does not
    /// match it, or a hole blob that does not, produces an EMPTY grid rather than a malformed
    /// one: an empty grid answers every query inertly, while a half filled one looks like
    /// terrain and is not.
    public Heightfield Build(ReadOnlySpan<byte> heightBlob, ReadOnlySpan<byte> holeBlob)
    {
        if (!Heightfield.IsValidSize(Size))
        {
            return new Heightfield();
        }

        int samples = Size * Size;
        if ((heightBlob.Length != (samples * sizeof(ushort))) || (holeBlob.Length != samples))
        {
            return new Heightfield();
        }

        Heightfield field = new Heightfield(Size, WorldSize, MinY, MaxY);
        heightBlob.CopyTo(MemoryMarshal.AsBytes(field.Samples));
        _ = field.SetHoles(holeBlob);
        return field;
    }
}
