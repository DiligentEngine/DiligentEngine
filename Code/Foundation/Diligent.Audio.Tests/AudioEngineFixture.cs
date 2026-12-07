using System.Collections.Generic;

using static Diligent.Core.Math;

namespace Diligent.Audio.Tests;

/// What every engine test is built out of: a tone, a clip carrying it, and a headless engine to
/// play it through.
///
/// A HEADLESS engine opens no device, so `Update` pumps the mixer itself and the whole voice state
/// machine runs deterministically here, in the cooker, and on a build machine with no sound card.
internal static class AudioEngineFixture
{
    public static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// A sine at a plain amplitude, interleaved across the channels asked for.
    public static void MakeTone(float seconds, uint sampleRate, uint channels,
        List<short> outSamples, float frequency = 440.0f, float amplitude = 0.5f)
    {
        int frameCount = (int)(seconds * sampleRate);
        for (int frame = 0; frame < frameCount; frame++)
        {
            float t = frame / (float)sampleRate;
            float value = amplitude * Sin(2.0f * 3.14159265f * frequency * t);
            short sample = (short)(value * 32000.0f);
            for (uint channel = 0; channel < channels; channel++)
            {
                outSamples.Add(sample);
            }
        }
    }

    /// A clip whose encoded payload is a real wav, so the engine decodes and registers it exactly
    /// as it would a cooked one.
    ///
    /// THE CALLER OWNS what comes back, and disposes it: a clip's disposal is what tells the
    /// engines to let go of what they registered for it.
    public static AudioClip? MakeToneClip(float seconds, uint sampleRate = 8000,
        uint channels = 1)
    {
        List<short> samples = [];
        MakeTone(seconds, sampleRate, channels, samples);

        AudioClip clip = new AudioClip();
        if (!AudioCodec.EncodeWav(samples.ToArray(), channels, sampleRate, clip.EncodedData))
        {
            clip.Dispose();
            return null;
        }

        if (!AudioCodec.Probe(clip.EncodedBytes, out AudioClipMetadata metadata))
        {
            clip.Dispose();
            return null;
        }

        clip.Channels = metadata.Channels;
        clip.SampleRate = metadata.SampleRate;
        clip.FrameCount = metadata.FrameCount;
        clip.DurationSeconds = metadata.DurationSeconds;
        return clip;
    }

    /// The default settings a test runs on: headless, a small pool so contention is reachable, and
    /// NO merge window, so two plays of one clip stay two voices unless the case is about merging.
    ///
    /// The Beef wrote this as a mixin so what it handed back lived in the caller's scope; in C# the
    /// collector owns it.
    public static AudioEngineSettings HeadlessSettings(uint voiceCount = 8,
        uint streamVoiceCount = 2, float dedupeWindowSeconds = 0.0f) => new AudioEngineSettings
        {
            Headless = true,
            VoiceCount = voiceCount,
            StreamVoiceCount = streamVoiceCount,
            DedupeWindowSeconds = dedupeWindowSeconds,
        };
}
