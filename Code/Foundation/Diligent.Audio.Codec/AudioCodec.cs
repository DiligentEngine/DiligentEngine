using System;
using System.Collections.Generic;
using MiniAudio;

using static Diligent.Core.Math;
using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// Audio containers with no device: probe, decode to PCM, write WAV and reduce to waveform peaks,
/// over the containers a cooked clip keeps (wav, ogg, mp3, flac).
///
/// A library of its own, needing no device: the cook (force-mono, trim, normalize), the editor's
/// previews and thumbnails, and the engine's decode of a clip before it plays all go through
/// here, so every audio backend is handed the same samples. Pure functions: no state, safe from
/// any thread.
public static unsafe class AudioCodec
{
    /// How many samples a decode reads at a time. A frame is that over the channel count.
    private const int ChunkSamples = 4096;

    /// Probes an encoded container for its shape. False when the bytes are not audio it can read,
    /// rather than answering a shape of nothing.
    public static bool Probe(ReadOnlySpan<byte> encoded, out AudioClipMetadata outMetadata)
    {
        outMetadata = default;
        if (encoded.IsEmpty)
        {
            return false;
        }

        fixed (byte* bytes = encoded)
        {
            mab_decoder* decoder = mab_decoder_create_memory(bytes, (nuint)encoded.Length,
                (uint)mab_format.S16, 0, 0);
            if (decoder is null)
            {
                return false;
            }

            try
            {
                outMetadata.Channels = mab_decoder_get_channels(decoder);
                outMetadata.SampleRate = mab_decoder_get_sample_rate(decoder);

                ulong frames = 0;
                if (mab_decoder_get_length_frames(decoder, &frames) == 0)
                {
                    outMetadata.FrameCount = frames;
                    outMetadata.DurationSeconds = (outMetadata.SampleRate > 0)
                        ? (float)((double)frames / outMetadata.SampleRate)
                        : 0.0f;
                }

                return outMetadata.IsValid;
            }
            finally
            {
                mab_decoder_destroy(decoder);
            }
        }
    }

    /// Decodes to interleaved sixteen bit samples.
    ///
    /// A target of nought channels keeps the source's own; ONE downmixes to mono, which is the
    /// force to mono import path and what a spatial voice needs: a stereo source spatialises as
    /// two sources at one point, which images as nothing in particular.
    public static bool DecodeToPcm16(ReadOnlySpan<byte> encoded, uint targetChannels,
        List<short> outSamples, out AudioClipMetadata outMetadata)
    {
        ArgumentNullException.ThrowIfNull(outSamples);

        outMetadata = default;
        outSamples.Clear();
        if (encoded.IsEmpty)
        {
            return false;
        }

        fixed (byte* bytes = encoded)
        {
            mab_decoder* decoder = mab_decoder_create_memory(bytes, (nuint)encoded.Length,
                (uint)mab_format.S16, targetChannels, 0);
            if (decoder is null)
            {
                return false;
            }

            try
            {
                outMetadata.Channels = mab_decoder_get_channels(decoder);
                outMetadata.SampleRate = mab_decoder_get_sample_rate(decoder);
                if (outMetadata.Channels == 0)
                {
                    return false;
                }

                short* chunk = stackalloc short[ChunkSamples];
                ulong chunkFrames = (ulong)(ChunkSamples / (int)outMetadata.Channels);

                while (true)
                {
                    ulong read = 0;
                    int result = mab_decoder_read_pcm_frames(decoder, chunk, chunkFrames, &read);

                    for (ulong i = 0; i < read * outMetadata.Channels; i++)
                    {
                        outSamples.Add(chunk[(int)i]);
                    }

                    outMetadata.FrameCount += read;

                    if ((result != 0) || (read < chunkFrames))
                    {
                        break;
                    }
                }

                outMetadata.DurationSeconds = (outMetadata.SampleRate > 0)
                    ? (float)((double)outMetadata.FrameCount / outMetadata.SampleRate)
                    : 0.0f;
                return outMetadata.FrameCount > 0;
            }
            finally
            {
                mab_decoder_destroy(decoder);
            }
        }
    }

    /// Decodes to interleaved floats, which is what the mixer holds a decoded clip as.
    public static bool DecodeToFloat(ReadOnlySpan<byte> encoded, uint targetChannels,
        List<float> outSamples, out uint outChannels, out ulong outFrameCount)
    {
        ArgumentNullException.ThrowIfNull(outSamples);

        outChannels = 0;
        outFrameCount = 0;
        outSamples.Clear();
        if (encoded.IsEmpty)
        {
            return false;
        }

        fixed (byte* bytes = encoded)
        {
            mab_decoder* decoder = mab_decoder_create_memory(bytes, (nuint)encoded.Length,
                (uint)mab_format.F32, targetChannels, 0);
            if (decoder is null)
            {
                return false;
            }

            try
            {
                outChannels = mab_decoder_get_channels(decoder);
                if (outChannels == 0)
                {
                    return false;
                }

                float* chunk = stackalloc float[ChunkSamples];
                ulong chunkFrames = (ulong)(ChunkSamples / (int)outChannels);

                while (true)
                {
                    ulong read = 0;
                    int result = mab_decoder_read_pcm_frames(decoder, chunk, chunkFrames, &read);

                    for (ulong i = 0; i < read * outChannels; i++)
                    {
                        outSamples.Add(chunk[(int)i]);
                    }

                    outFrameCount += read;

                    if ((result != 0) || (read < chunkFrames))
                    {
                        break;
                    }
                }

                return outFrameCount > 0;
            }
            finally
            {
                mab_decoder_destroy(decoder);
            }
        }
    }

    /// Encodes interleaved sixteen bit samples as a WAV container.
    ///
    /// A canonical header and the samples after it, with no encoder state at all: WAV is the one
    /// container written back, and the import transforms are lossless into it.
    public static bool EncodeWav(ReadOnlySpan<short> samples, uint channels, uint sampleRate,
        List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        outBytes.Clear();
        if ((channels == 0) || (sampleRate == 0) || ((samples.Length % (int)channels) != 0))
        {
            return false;
        }

        uint dataBytes = (uint)(samples.Length * sizeof(short));
        uint byteRate = sampleRate * channels * sizeof(short);
        ushort blockAlign = (ushort)(channels * sizeof(short));

        void PushText(string text)
        {
            foreach (char c in text)
            {
                outBytes.Add((byte)c);
            }
        }

        void PushU32(uint value)
        {
            outBytes.Add((byte)(value & 0xFF));
            outBytes.Add((byte)((value >> 8) & 0xFF));
            outBytes.Add((byte)((value >> 16) & 0xFF));
            outBytes.Add((byte)((value >> 24) & 0xFF));
        }

        void PushU16(ushort value)
        {
            outBytes.Add((byte)(value & 0xFF));
            outBytes.Add((byte)((value >> 8) & 0xFF));
        }

        PushText("RIFF");
        PushU32(36 + dataBytes);
        PushText("WAVE");
        PushText("fmt ");
        PushU32(16);

        // Uncompressed.
        PushU16(1);
        PushU16((ushort)channels);
        PushU32(sampleRate);
        PushU32(byteRate);
        PushU16(blockAlign);
        PushU16(16);
        PushText("data");
        PushU32(dataBytes);

        ReadOnlySpan<byte> raw = System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples);
        for (int i = 0; i < (int)dataBytes; i++)
        {
            outBytes.Add(raw[i]);
        }

        return true;
    }

    /// Reduces an encoded container to per bucket PEAK magnitudes, which is the waveform an editor
    /// draws.
    ///
    /// The peak rather than the average, because an average over a bucket of an oscillating signal
    /// is nothing at all and would draw a flat line.
    public static bool BuildWaveformPeaks(ReadOnlySpan<byte> encoded, uint buckets,
        List<float> outPeaks)
    {
        ArgumentNullException.ThrowIfNull(outPeaks);

        outPeaks.Clear();
        if (encoded.IsEmpty || (buckets == 0))
        {
            return false;
        }

        fixed (byte* bytes = encoded)
        {
            mab_decoder* decoder = mab_decoder_create_memory(bytes, (nuint)encoded.Length,
                (uint)mab_format.F32, 0, 0);
            if (decoder is null)
            {
                return false;
            }

            try
            {
                uint channels = mab_decoder_get_channels(decoder);
                if (channels == 0)
                {
                    return false;
                }

                // The total drives the frame to bucket mapping. Some containers cannot report it,
                // and those are collected first and bucketed once the total is known.
                ulong totalFrames = 0;
                _ = mab_decoder_get_length_frames(decoder, &totalFrames);

                // A new array is already zeroed, which is what the Beef's clear loop did.
                float[] peaks = new float[buckets];

                float* chunk = stackalloc float[ChunkSamples];
                ulong chunkFrames = (ulong)(ChunkSamples / (int)channels);
                ulong cursor = 0;
                List<float> unknownLength = [];

                while (true)
                {
                    ulong read = 0;
                    int result = mab_decoder_read_pcm_frames(decoder, chunk, chunkFrames, &read);

                    for (ulong frame = 0; frame < read; frame++)
                    {
                        float peak = 0.0f;
                        for (uint c = 0; c < channels; c++)
                        {
                            float magnitude = Abs(chunk[(int)((frame * channels) + c)]);
                            if (magnitude > peak)
                            {
                                peak = magnitude;
                            }
                        }

                        if (totalFrames > 0)
                        {
                            int bucket = (int)System.Math.Min(
                                (cursor + frame) * buckets / totalFrames, (ulong)(buckets - 1));
                            if (peak > peaks[bucket])
                            {
                                peaks[bucket] = peak;
                            }
                        }
                        else
                        {
                            unknownLength.Add(peak);
                        }
                    }

                    cursor += read;
                    if ((result != 0) || (read < chunkFrames))
                    {
                        break;
                    }
                }

                if (cursor == 0)
                {
                    return false;
                }

                if (totalFrames == 0)
                {
                    // Now the total IS known, so the collected peaks can be bucketed.
                    ulong total = (ulong)unknownLength.Count;
                    for (ulong i = 0; i < total; i++)
                    {
                        int bucket = (int)System.Math.Min(i * buckets / total,
                            (ulong)(buckets - 1));
                        if (unknownLength[(int)i] > peaks[bucket])
                        {
                            peaks[bucket] = unknownLength[(int)i];
                        }
                    }
                }

                for (int i = 0; i < (int)buckets; i++)
                {
                    outPeaks.Add(Min(peaks[i], 1.0f));
                }

                return true;
            }
            finally
            {
                mab_decoder_destroy(decoder);
            }
        }
    }
}
