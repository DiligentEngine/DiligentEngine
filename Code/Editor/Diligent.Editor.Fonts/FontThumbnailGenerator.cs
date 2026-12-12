using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Fonts;
using Diligent.Fonts.Coverage.Baker;
using Diligent.Fonts.Pipeline;
using Diligent.Imaging;
using Diligent.VFS;

namespace Diligent.Editor.Fonts;

/// A font's thumbnail: "Ag" at 72px from the source bytes, centred on the tile ground.
public sealed class FontThumbnailGenerator : IThumbnailGenerator
{
    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("FontAsset");
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry; see open question 6.")]
    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(outPrepared);

        if (instance.ReadObject() is not FontAsset asset || asset.FileName.IsEmpty)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        IStream? stream = sources.Open(asset.FileName.Value, FileMode.Read);
        if ((stream == null) || !stream.IsValid || (stream.Size() <= 0))
        {
            (stream as IDisposable)?.Dispose();
            return Result.Fail(ErrorCode.NotFound);
        }

        // Handed over UNREAD: the file is drained on the worker.
        outPrepared.TakeStream(stream);
        return Result.Ok;
    }

    public Result Generate(ReadOnlySpan<byte> payload, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);

        FontLoadOptions options = new FontLoadOptions
        {
            PixelHeight = 72.0f,
            FirstCodepoint = 'A',
            LastCodepoint = 'g',
            AtlasWidth = 512,
            AtlasHeight = 512,
            OversampleX = 1,
            OversampleY = 1,
        };

        if (!FontBaker.Bake(payload, options).TryGetValue(out BakedFontData? data))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Diligent.Fonts.Coverage.BakedFontAtlas atlas = data!.Atlas!;
        int[] sample = ['A', 'g'];
        AtlasRegion[] regions = new AtlasRegion[2];
        for (int i = 0; i < 2; i++)
        {
            if (!atlas.TryGetRegion(atlas.GlyphFor(sample[i]), out regions[i]))
            {
                return Result.Fail(ErrorCode.NotFound);
            }
        }

        float pen = 0.0f;
        float minX = 0.0f;
        float minY = 0.0f;
        float maxX = 0.0f;
        float maxY = 0.0f;
        for (int i = 0; i < 2; i++)
        {
            AtlasRegion r = regions[i];
            float x0 = pen + r.OffsetX;

            // y down, negative above the baseline.
            float y0 = r.OffsetY;
            minX = (i == 0) ? x0 : System.Math.Min(minX, x0);
            minY = (i == 0) ? y0 : System.Math.Min(minY, y0);
            maxX = System.Math.Max(maxX, x0 + r.Width);
            maxY = System.Math.Max(maxY, y0 + r.Height);
            pen += r.AdvanceX;
        }

        uint tile = ThumbnailService.ThumbnailSize;

        // The GPU stage's tile ground, and the ink over it.
        byte[] ground = [26, 28, 33];
        byte[] ink = [225, 227, 232];
        byte[] destination = new byte[(int)tile * (int)tile * 4];
        for (int i = 0; i < destination.Length; i += 4)
        {
            destination[i] = ground[0];
            destination[i + 1] = ground[1];
            destination[i + 2] = ground[2];
            destination[i + 3] = 255;
        }

        int shiftX = (int)(((tile - (maxX - minX)) * 0.5f) - minX);
        int shiftY = (int)(((tile - (maxY - minY)) * 0.5f) - minY);
        Span<byte> coverage = atlas.PixelData;
        int atlasW = (int)atlas.Width;
        pen = 0.0f;
        for (int i = 0; i < 2; i++)
        {
            AtlasRegion r = regions[i];
            int destX = (int)(pen + r.OffsetX) + shiftX;
            int destY = (int)r.OffsetY + shiftY;
            for (int sy = 0; sy < r.Height; sy++)
            {
                int y = destY + sy;
                if ((y < 0) || (y >= (int)tile))
                {
                    continue;
                }

                for (int sx = 0; sx < r.Width; sx++)
                {
                    int x = destX + sx;
                    if ((x < 0) || (x >= (int)tile))
                    {
                        continue;
                    }

                    uint alpha = coverage[((r.Y + sy) * atlasW) + r.X + sx];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    int texel = (((int)y * (int)tile) + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        destination[texel + c] = (byte)(((ink[c] * alpha)
                            + (destination[texel + c] * (255 - alpha))) / 255);
                    }
                }
            }

            pen += r.AdvanceX;
        }

        outImage.ReplaceData(tile, tile, PixelFormat.RGBA8, destination);
        return Result.Ok;
    }
}
