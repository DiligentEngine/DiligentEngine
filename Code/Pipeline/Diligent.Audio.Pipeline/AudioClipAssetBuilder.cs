using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline;

/// Cooks an audio clip into its record plus the container bytes a runtime decodes.
///
/// A destructive option re-encodes, meaning decode, process, then write a wave container. Everything
/// else passes the ORIGINAL container through untouched, which keeps a compressed source compressed.
public sealed class AudioClipAssetBuilder : IAssetBuilder
{
    /// The stream the container bytes travel in.
    public const string DataStreamName = "data";

    public Type AssetType => typeof(AudioClipAsset);

    public Type ProductType => typeof(Resource.AudioClipSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioClipAsset clip = (AudioClipAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<byte> container = [];
        Result read = AssetSource.ReadBytes(context, clip.FileName.Value, container);
        if (!read.IsOk)
        {
            return read;
        }

        // Validated here so an undecodable source fails the COOK rather than reaching a runtime
        // that can do nothing about it.
        if (!AudioCodec.Probe(CollectionsMarshal.AsSpan(container),
                out AudioClipMetadata metadata))
        {
            string name = clip.FileName.Value;
            GlobalLogger.Log(LogLevel.Error,
                $"Audio: '{name}' is not decodable, so the cook failed");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string containerSuffix = ImportPaths.ExtensionLower(clip.FileName.Value);

        if (clip.ForceMono || clip.TrimTrailingSilence || clip.Normalize)
        {
            Result transformed = ApplyTransforms(clip, container, ref metadata);
            if (!transformed.IsOk)
            {
                return transformed;
            }

            containerSuffix = "wav";
        }

        Resource.AudioClipSource cooked = new Resource.AudioClipSource
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            Gain = clip.Gain,
            Loop = clip.Loop,
            LoopStartFrame = clip.LoopStartFrame,
            LoopEndFrame = clip.LoopEndFrame,
            Stream = clip.Stream,
            KeepCompressed = clip.KeepCompressed,
            ContainerExtension = containerSuffix,
        };

        Result written = context.Output.WriteObject(cooked);
        if (!written.IsOk)
        {
            return written;
        }

        return context.Output.WriteData(DataStreamName, CollectionsMarshal.AsSpan(container));
    }

    /// Decodes, processes, and re-encodes as a wave container, replacing what was passed in.
    private static Result ApplyTransforms(AudioClipAsset asset, List<byte> container,
        ref AudioClipMetadata metadata)
    {
        List<short> samples = [];
        if (!AudioCodec.DecodeToPcm16(CollectionsMarshal.AsSpan(container),
                asset.ForceMono ? 1u : 0u, samples, out AudioClipMetadata decoded))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (asset.TrimTrailingSilence)
        {
            TrimSilence(samples, ref decoded);
        }

        if (asset.Normalize && (samples.Count != 0))
        {
            NormalizePeak(samples);
        }

        List<byte> wav = [];
        if (!AudioCodec.EncodeWav(CollectionsMarshal.AsSpan(samples), decoded.Channels,
                decoded.SampleRate, wav))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        container.Clear();
        container.AddRange(wav);
        metadata = decoded;
        return Result.Ok;
    }

    /// Drops the silent tail, keeping ten milliseconds of pad so nothing clicks (AudioEdits, as the
    /// import window's note says it).
    private static void TrimSilence(List<short> samples, ref AudioClipMetadata metadata)
    {
        if (metadata.Channels == 0)
        {
            return;
        }

        int keepFrames = AudioEdits.AudibleFrames(CollectionsMarshal.AsSpan(samples),
            metadata.Channels, metadata.SampleRate);
        int keep = keepFrames * (int)metadata.Channels;
        if (keep < samples.Count)
        {
            samples.RemoveRange(keep, samples.Count - keep);
        }

        metadata.FrameCount = (ulong)keepFrames;
        metadata.DurationSeconds = (metadata.SampleRate > 0)
            ? (float)((double)keepFrames / metadata.SampleRate)
            : 0.0f;
    }

    /// Scales so the loudest sample lands a decibel below full scale (AudioEdits).
    private static void NormalizePeak(List<short> samples)
    {
        int peak = AudioEdits.Peak(CollectionsMarshal.AsSpan(samples));
        if (peak <= 0)
        {
            return;
        }

        float scale = AudioEdits.NormalizeTarget / peak;
        for (int i = 0; i < samples.Count; i++)
        {
            float scaled = Clamp(samples[i] * scale, -32768.0f, 32767.0f);
            samples[i] = (short)scaled;
        }
    }
}
