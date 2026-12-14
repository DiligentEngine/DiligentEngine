using System.Collections.Generic;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Audio.Codec.Tests;

/// The codec: encoding, probing and decoding a container, and each container a cooked clip keeps
/// (Data/Tests/Audio, from make-fixtures.sh: a quarter second of a 440 Hz tone at half amplitude,
/// mono, 22050 Hz) probed, decoded to both sample formats, made two channels and reduced to peaks.
public sealed class AudioCodecTests
{
    private static byte[] Fixture(string name)
    {
        string path = DataRoot.DataPath(DataRoot.FindDataRoot(), $"Tests/Audio/{name}");
        List<byte> bytes = [];
        Assert.True(ReadFile(path, bytes).IsOk, $"{path} reads");
        return bytes.ToArray();
    }

    [Fact]
    public void EachContainerProbesDecodesMakesTwoChannelsAndGivesPeaks()
    {
        foreach (string name in new[] { "tone.wav", "tone.flac", "tone.ogg", "tone.mp3" })
        {
            byte[] bytes = Fixture(name);

            Assert.True(AudioCodec.Probe(bytes, out AudioClipMetadata probed), name);
            Assert.True((probed.Channels == 1) && (probed.SampleRate == 22050), name);

            List<float> floats = [];
            Assert.True(AudioCodec.DecodeToFloat(bytes, 0, floats, out uint channels,
                out ulong frames), name);
            Assert.True(channels == 1, name);
            // A quarter second; lossy encoders pad a frame or two at the edges.
            float seconds = frames / 22050.0f;
            Assert.True(Abs(seconds - 0.25f) < 0.03f, $"{name}: {seconds} s");
            Assert.True(floats.Count == (int)frames, name);
            float peak = 0.0f;
            foreach (float sample in floats)
            {
                peak = Max(peak, Abs(sample));
            }

            // The tone's amplitude, in every container.
            Assert.True(Abs(peak - 0.5f) < 0.05f, $"{name}: peak {peak}");

            List<short> shorts = [];
            Assert.True(AudioCodec.DecodeToPcm16(bytes, 0, shorts,
                out AudioClipMetadata decoded16), name);
            Assert.True(decoded16.FrameCount == frames, name);

            // Asked for two channels, a mono file comes out as two equal ones.
            List<float> stereo = [];
            Assert.True(AudioCodec.DecodeToFloat(bytes, 2, stereo, out uint stereoChannels,
                out ulong stereoFrames), name);
            Assert.True((stereoChannels == 2) && (stereo.Count == (int)stereoFrames * 2)
                && (stereoFrames == frames), name);
            Assert.True(stereo[200] == stereo[201], name);

            List<float> peaks = [];
            Assert.True(AudioCodec.BuildWaveformPeaks(bytes, 8, peaks), name);
            Assert.True((peaks.Count == 8) && (peaks[3] > 0.4f), name);
        }
    }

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
