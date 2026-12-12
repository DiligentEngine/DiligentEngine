using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Imaging;
using Diligent.VFS;

namespace Diligent.Editor.Audio;

/// A clip's thumbnail: its peak envelope as a teal bar strip on the tile ground, from the encoded
/// source bytes.
public sealed class AudioClipThumbnailGenerator : IThumbnailGenerator
{
    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("AudioClipAsset");
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry; see open question 6.")]
    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(outPrepared);

        if (instance.ReadObject() is not AudioClipAsset asset || asset.FileName.IsEmpty)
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

        uint tile = ThumbnailService.ThumbnailSize;
        List<float> peaks = [];
        if (!AudioCodec.BuildWaveformPeaks(payload, tile, peaks) || (peaks.Count != (int)tile))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        byte[] ground = [26, 28, 33];

        // The clip page's waveform teal.
        byte[] bar = [64, 200, 190];
        byte[] destination = new byte[(int)tile * (int)tile * 4];
        for (int i = 0; i < destination.Length; i += 4)
        {
            destination[i] = ground[0];
            destination[i + 1] = ground[1];
            destination[i + 2] = ground[2];
            destination[i + 3] = 255;
        }

        int mid = (int)tile / 2;
        for (int x = 0; x < (int)tile; x++)
        {
            int half = System.Math.Max(1, (int)(peaks[x] * (mid - 2)));
            for (int y = mid - half; y < (mid + half); y++)
            {
                int texel = ((y * (int)tile) + x) * 4;
                destination[texel] = bar[0];
                destination[texel + 1] = bar[1];
                destination[texel + 2] = bar[2];
            }
        }

        outImage.ReplaceData(tile, tile, PixelFormat.RGBA8, destination);
        return Result.Ok;
    }
}
