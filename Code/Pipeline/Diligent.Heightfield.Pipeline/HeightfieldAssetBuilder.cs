namespace Diligent.Heightfield.Pipeline;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Heightfield.Resource;
using Diligent.Image.IO;
using Diligent.Pipeline.Core;

/// Cooks a heightfield into its metadata object plus a heights stream.
public sealed class HeightfieldAssetBuilder : IAssetBuilder
{
    /// The smallest span anything here is allowed to have.
    private const float MinSpan = 0.001f;

    public Type AssetType => typeof(HeightfieldAsset);

    /// The SERIALIZED cooked form rather than the runtime product, because the cook stamps this onto
    /// the instance and the runtime reconstructs by that name. The factory's product type is the
    /// runtime grid a bind matches, and the two differ on purpose, as they do for textures.
    public Type ProductType => typeof(HeightfieldSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two, since the cooked form changed from the runtime grid to its source; three since
    /// 2026-09-23, when the holes stream joined the heights, so every heightfield re-cooks.
    public int Version => 3;

    /// An EMBEDDED heightfield, meaning one with no file name, reads its authored heights sidecar,
    /// so the recipe hash has to chain those bytes: the envelope hash does not cover a sidecar, and
    /// a sculpt save has to re-cook. An IMPORTED one chains the heightmap file instead, which the
    /// implicit file name already covers.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        HeightfieldAsset field = (HeightfieldAsset)asset;
        if (field.FileName.Value.Length == 0)
        {
            outDeps.AddSourceStream(HeightfieldSource.HeightStream);
            outDeps.AddSourceStream(HeightfieldSource.HoleStream);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        HeightfieldAsset authored = (HeightfieldAsset)asset;

        // The fields should already be valid, but they are snapped defensively so a malformed asset
        // still cooks a LEGAL grid rather than breaking the runtime's contracts further down: the
        // size onto the valid ladder, the footprint away from zero, since a zero span turns the
        // world to grid arithmetic into NaN and hands the physics engine a zero scale, and the
        // height range open, since a closed one quantises every sample to one height and divides by
        // zero on the way back.
        int size = Heightfield.IsValidSize(authored.Size)
            ? authored.Size
            : Heightfield.NextValidSize(authored.Size);
        Float2 worldSize = new Float2(
            (authored.WorldSize.X > MinSpan) ? authored.WorldSize.X : MinSpan,
            (authored.WorldSize.Y > MinSpan) ? authored.WorldSize.Y : MinSpan);
        float minY = authored.MinY;
        float maxY = (authored.MaxY > authored.MinY + MinSpan)
            ? authored.MaxY
            : (authored.MinY + MinSpan);

        Heightfield field = new Heightfield(size, worldSize, minY, maxY);

        if (authored.FileName.Value.Length != 0)
        {
            List<byte> bytes = [];
            Result read = AssetSource.ReadBytes(context, authored.FileName.Value, bytes);
            if (!read.IsOk)
            {
                return read;
            }

            Diligent.Image.Image image = new Diligent.Image.Image();
            Result decoded =
                ImageIO.LoadImage16FromMemory(CollectionsMarshal.AsSpan(bytes), image);
            if (!decoded.IsOk)
            {
                return decoded;
            }

            HeightmapResample.ResampleR16(MemoryMarshal.Cast<byte, ushort>(image.PixelData),
                image.Width, image.Height, field);
        }
        else if (context.Source != null)
        {
            // EMBEDDED: the authored sidecar is the truth, an empty file name being what marks it
            // authoritative. A missing or mismatched blob leaves the grid flat, which is a
            // heightfield created on a page and never sculpted.
            ReadSamples(context, size, field);
            ReadHoles(context, size, field);
        }

        HeightfieldSource cooked = new HeightfieldSource();
        HeightfieldSource.FromHeightfield(field, cooked);
        Result written = context.Output.WriteObject(cooked);
        if (!written.IsOk)
        {
            return written;
        }

        Result heights = context.Output.WriteData(HeightfieldSource.HeightStream,
            HeightfieldSource.HeightBlob(field));
        if (!heights.IsOk)
        {
            return heights;
        }

        // ALWAYS, which is the one layout rule: a solid plane is bytes too.
        return context.Output.WriteData(HeightfieldSource.HoleStream,
            HeightfieldSource.HoleBlob(field));
    }

    private static void ReadSamples(AssetBuildContext context, int size, Heightfield field)
    {
        IStream? stream = context.Source!.ReadData(HeightfieldSource.HeightStream);
        if (stream == null)
        {
            return;
        }

        try
        {
            long streamSize = stream.Size();
            long expected = (long)size * size * sizeof(ushort);
            if (streamSize != expected)
            {
                return;
            }

            Span<byte> samples = MemoryMarshal.AsBytes(field.Samples);
            if (stream.Read(samples) != (int)streamSize)
            {
                // A partial read: flat beats half a terrain.
                samples.Clear();
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// The authored HOLES sidecar, which the hole brush persists. Absent, meaning a heightfield
    /// painted before holes existed, or mismatched, leaves the plane solid.
    private static void ReadHoles(AssetBuildContext context, int size, Heightfield field)
    {
        IStream? stream = context.Source!.ReadData(HeightfieldSource.HoleStream);
        if (stream == null)
        {
            return;
        }

        try
        {
            long streamSize = stream.Size();
            if (streamSize != ((long)size * size))
            {
                return;
            }

            byte[] plane = new byte[(int)streamSize];
            if (stream.Read(plane) == (int)streamSize)
            {
                _ = field.SetHoles(plane);
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
