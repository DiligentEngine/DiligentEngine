using System.Collections.Generic;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Audio.Tests;

/// The codec seam: encoding, probing and decoding a container.
public sealed class AudioCodecTests
{
    /// A short tone, which is a real signal rather than silence: a decoder that dropped every
    /// sample would still round trip silence perfectly.
    private static void MakeTone(List<short> outSamples, uint channels, uint sampleRate,
        float seconds)
    {
        int frames = (int)(sampleRate * seconds);
        outSamples.Clear();
        for (int frame = 0; frame < frames; frame++)
        {
            float phase = frame / (float)sampleRate * 440.0f * 2.0f * Pi;
            short sample = (short)(Sin(phase) * 16000.0f);
            for (uint c = 0; c < channels; c++)
            {
                outSamples.Add(sample);
            }
        }
    }

    [Fact]
    public void AToneEncodesProbesAndDecodesBack()
    {
        List<short> samples = [];
        MakeTone(samples, 1, 22050, 0.1f);

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, 22050, wav));

        // A canonical header, and the samples after it.
        Assert.Equal(44 + (samples.Count * 2), wav.Count);

        Assert.True(AudioCodec.Probe(wav.ToArray(), out AudioClipMetadata metadata));
        Assert.Equal(1u, metadata.Channels);
        Assert.Equal(22050u, metadata.SampleRate);
        Assert.Equal((ulong)samples.Count, metadata.FrameCount);
        Assert.True(Abs(metadata.DurationSeconds - 0.1f) < 0.01f);

        List<short> decoded = [];
        Assert.True(AudioCodec.DecodeToPcm16(wav.ToArray(), 0, decoded,
            out AudioClipMetadata decodedMetadata));
        Assert.Equal(1u, decodedMetadata.Channels);
        Assert.Equal(samples.Count, decoded.Count);

        // Sixteen bit in, sixteen bit out, uncompressed: it comes back EXACTLY.
        for (int i = 0; i < samples.Count; i++)
        {
            Assert.Equal(samples[i], decoded[i]);
        }
    }

    /// A stereo source asked for one channel comes back MONO, which is the force to mono import
    /// path: a stereo source spatialises as two sources at one point and images as nothing in
    /// particular.
    [Fact]
    public void AStereoSourceDownmixesToMono()
    {
        List<short> samples = [];
        MakeTone(samples, 2, 22050, 0.05f);

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 2, 22050, wav));

        List<short> decoded = [];
        Assert.True(AudioCodec.DecodeToPcm16(wav.ToArray(), 1, decoded,
            out AudioClipMetadata metadata));
        Assert.Equal(1u, metadata.Channels);
        Assert.Equal(samples.Count / 2, decoded.Count);
    }

    [Fact]
    public void ADecodeToFloatAnswersTheSameShape()
    {
        List<short> samples = [];
        MakeTone(samples, 2, 22050, 0.05f);

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 2, 22050, wav));

        List<float> decoded = [];
        Assert.True(AudioCodec.DecodeToFloat(wav.ToArray(), 0, decoded, out uint channels,
            out ulong frames));
        Assert.Equal(2u, channels);
        Assert.Equal((ulong)(samples.Count / 2), frames);
        Assert.Equal(samples.Count, decoded.Count);
    }

    /// Bytes that are not audio are REFUSED rather than probed into a shape of nothing, which a
    /// caller would read as a valid empty clip.
    [Fact]
    public void NonsenseIsRefusedRatherThanProbedEmpty()
    {
        byte[] nonsense = new byte[128];
        for (int i = 0; i < nonsense.Length; i++)
        {
            nonsense[i] = (byte)i;
        }

        Assert.False(AudioCodec.Probe(nonsense, out AudioClipMetadata metadata));
        Assert.False(metadata.IsValid);

        Assert.False(AudioCodec.Probe([], out AudioClipMetadata none));
        Assert.False(none.IsValid);
    }

    /// A degenerate encode is refused: a sample count that is not a whole number of frames would
    /// write a header that disagrees with its own payload.
    [Fact]
    public void ADegenerateEncodeIsRefused()
    {
        short[] samples = [0, 0, 0];

        List<byte> wav = [];

        // Three samples over two channels is not a whole number of frames.
        Assert.False(AudioCodec.EncodeWav(samples, 2, 22050, wav));
        Assert.False(AudioCodec.EncodeWav(samples, 0, 22050, wav));
        Assert.False(AudioCodec.EncodeWav(samples, 1, 0, wav));
    }

    /// The waveform buckets the signal by PEAK, so a tone reads as loud and silence as nothing. An
    /// average would read a tone as silence too.
    [Fact]
    public void TheWaveformBucketsByPeak()
    {
        List<short> samples = [];
        MakeTone(samples, 1, 22050, 0.2f);

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, 22050, wav));

        List<float> peaks = [];
        Assert.True(AudioCodec.BuildWaveformPeaks(wav.ToArray(), 32, peaks));
        Assert.Equal(32, peaks.Count);

        foreach (float peak in peaks)
        {
            Assert.True(peak > 0.1f);
            Assert.True(peak <= 1.0f);
        }
    }

    [Fact]
    public void SilenceReadsAsNearlyNothing()
    {
        short[] samples = new short[4096];

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples, 1, 22050, wav));

        List<float> peaks = [];
        Assert.True(AudioCodec.BuildWaveformPeaks(wav.ToArray(), 16, peaks));
        foreach (float peak in peaks)
        {
            Assert.True(peak < 0.001f);
        }
    }

    [Fact]
    public void AWaveformOfNothingIsRefused()
    {
        List<float> peaks = [];
        Assert.False(AudioCodec.BuildWaveformPeaks([], 16, peaks));

        List<short> samples = [];
        MakeTone(samples, 1, 22050, 0.05f);
        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, 22050, wav));

        // No buckets to fill.
        Assert.False(AudioCodec.BuildWaveformPeaks(wav.ToArray(), 0, peaks));
    }
}
