namespace Diligent.Editor.Audio.Tests;

using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;
using Xunit;

/// The clip thumbnail and the audition's voice. (The pages' registrations are their own tests'; the
/// bus layout's rules are BusLayoutPageTests'.)
public class AudioEditorTests
{
    [Fact]
    public void TheThumbnailWaveformTracksTheClipsEnvelope()
    {
        const uint Rate = 8000;
        short[] samples = new short[Rate];
        for (uint i = 0; i < Rate; i++)
        {
            bool loud = (i >= (Rate / 3)) && (i < ((Rate * 2) / 3));
            samples[i] = loud ? (short)(((i % 8) < 4) ? 28000 : -28000) : (short)0;
        }

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples, 1, Rate, wav));

        AudioClipThumbnailGenerator generator = new AudioClipThumbnailGenerator();
        Diligent.Image.Image tile = new Diligent.Image.Image();
        Assert.True(generator.Generate([.. wav], tile).IsOk);
        Assert.Equal(ThumbnailService.ThumbnailSize, tile.Width);

        // The loud middle fills most of the strip; the silent edges keep only the survival midline.
        Assert.True(BarHeight(tile, 64) > 80);
        Assert.True(BarHeight(tile, 4) <= 4);
        Assert.True(BarHeight(tile, 124) <= 4);

        byte[] junk = new byte[16];
        Assert.True(generator.Generate(junk, tile).IsError);
    }

    /// The audition's voice: a paused audition is still the audition (the engine keeps the voice,
    /// and Play resumes it); only a finished or stopped voice ends it; none plays without an engine.
    [Fact]
    public void APausedAuditionIsStillTheAudition()
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
        };

        using AudioEngine engine = new AudioEngine(settings);
        AudioClip? clip = MakeToneClip(0.25f);
        Assert.NotNull(clip);

        AuditionVoice voice = new AuditionVoice(engine);
        Assert.True(voice.HasEngine);
        Assert.True(voice.Start(clip, new AudioPlayParams()));
        Assert.True(voice.IsPlaying);
        Assert.True(voice.Poll(out _));

        voice.SetPaused(true);
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        // Paused: still the audition.
        Assert.True(voice.Poll(out _));
        Assert.True(voice.IsPaused);
        Assert.True(voice.IsActive);

        voice.SetPaused(false);
        Assert.True(voice.Poll(out _));
        Assert.True(voice.IsPlaying);
        voice.SetVolume(0.5f);
        Assert.True(System.Math.Abs(voice.Volume - 0.5f) < 1e-5f);

        // Played again: the last voice stopped first, one at a time.
        Assert.True(voice.Start(clip, new AudioPlayParams()));
        voice.Stop();
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(voice.Poll(out _));
        Assert.False(voice.IsActive);

        AuditionVoice none = new AuditionVoice((AudioSubsystem?)null);
        Assert.False(none.HasEngine);
        Assert.False(none.Start(clip, new AudioPlayParams()));
    }

    private static int BarHeight(Diligent.Image.Image tile, int x)
    {
        System.Span<byte> px = tile.PixelData;
        int rows = 0;
        for (int y = 0; y < (int)tile.Height; y++)
        {
            int p = ((y * (int)tile.Width) + x) * 4;

            // The teal's green channel.
            if (px[p + 1] > 150)
            {
                rows++;
            }
        }

        return rows;
    }

    /// A short tone whose payload is a real wav, decoded as a cooked clip would be.
    private static AudioClip? MakeToneClip(float seconds)
    {
        int frames = (int)(seconds * 8000.0f);
        short[] samples = new short[frames];
        for (int frame = 0; frame < frames; frame++)
        {
            samples[frame] = (short)(16000.0f
                * System.MathF.Sin(2.0f * System.MathF.PI * 440.0f * frame / 8000.0f));
        }

        AudioClip clip = new AudioClip();
        if (!AudioCodec.EncodeWav(samples, 1, 8000, clip.EncodedData))
        {
            return null;
        }

        if (!AudioCodec.Probe(clip.EncodedBytes, out AudioClipMetadata metadata))
        {
            return null;
        }

        clip.Channels = metadata.Channels;
        clip.SampleRate = metadata.SampleRate;
        clip.FrameCount = metadata.FrameCount;
        clip.DurationSeconds = metadata.DurationSeconds;
        return clip;
    }
}
