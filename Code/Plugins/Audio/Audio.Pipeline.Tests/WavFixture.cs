using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Xunit;

namespace Diligent.Audio.Pipeline.Tests;

/// Tones encoded as WAV, and the sampler chunk a loop point lives in.
///
/// A REAL container rather than a stand in, because the cook writes the source bytes through
/// untouched and the probe reads its metadata back out of them: a fixture that was not really a WAV
/// would measure neither.
internal static class WavFixture
{
    /// A sine at four hundred and forty, interleaved across the channels.
    public static void Tone(float seconds, uint sampleRate, uint channels, List<short> outSamples,
        float amplitude = 0.5f)
    {
        int frameCount = (int)(seconds * sampleRate);
        for (int frame = 0; frame < frameCount; frame++)
        {
            float t = (float)frame / sampleRate;
            short sample = (short)(amplitude * MathF.Sin(2.0f * MathF.PI * 440.0f * t) * 32000.0f);
            for (uint channel = 0; channel < channels; channel++)
            {
                outSamples.Add(sample);
            }
        }
    }

    public static void ToneWav(float seconds, List<byte> outWav, uint sampleRate = 8000,
        uint channels = 1, float amplitude = 0.5f)
    {
        List<short> samples = [];
        Tone(seconds, sampleRate, channels, samples, amplitude);
        Assert.True(AudioCodec.EncodeWav(CollectionsMarshal.AsSpan(samples), channels, sampleRate,
            outWav));
    }

    /// Appends a sampler chunk carrying ONE forward loop, and patches the container's size field so
    /// the file stays well formed.
    public static void AppendSampleLoop(List<byte> wav, uint loopStart, uint loopEnd)
    {
        foreach (char c in "smpl")
        {
            wav.Add((byte)c);
        }

        // The sampler fields plus one loop record.
        PushU32(wav, 36 + 24);

        for (int i = 0; i < 7; i++)
        {
            // Manufacturer through to the timecode offset.
            PushU32(wav, 0);
        }

        // One loop.
        PushU32(wav, 1);

        // No sampler specific data.
        PushU32(wav, 0);

        // The loop's id.
        PushU32(wav, 0);

        // Forward.
        PushU32(wav, 0);
        PushU32(wav, loopStart);
        PushU32(wav, loopEnd);

        // No fractional tuning.
        PushU32(wav, 0);

        // Play forever.
        PushU32(wav, 0);

        uint riffSize = (uint)wav.Count - 8;
        wav[4] = (byte)(riffSize & 0xFF);
        wav[5] = (byte)((riffSize >> 8) & 0xFF);
        wav[6] = (byte)((riffSize >> 16) & 0xFF);
        wav[7] = (byte)((riffSize >> 24) & 0xFF);
    }

    private static void PushU32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)(value & 0xFF));
        bytes.Add((byte)((value >> 8) & 0xFF));
        bytes.Add((byte)((value >> 16) & 0xFF));
        bytes.Add((byte)((value >> 24) & 0xFF));
    }
}
