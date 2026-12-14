using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Core;
using Diligent.Core.IO;
using Xunit;

namespace Diligent.Editor.Audio.Tests;

/// The import window's preview of a sound file: read off the main thread, then its waveform and its
/// facts (length, channels and rate, peak). Play needs an audio engine, which a test has none of,
/// and says so. A file that does not decode says that instead. The file's settings show on the
/// waveform: the trimmed tail shaded, the bars normalized, as each changes.
public class SoundFilePreviewTests
{
    private const uint Rate = 8000;

    [Fact]
    public void ReadOffTheMainThreadThenTheWaveformWithItsLengthChannelsAndRateAndPeak()
    {
        // One second of mono 8 kHz at half scale: a peak of -6.0 dB.
        short[] samples = HalfScale(Rate);

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples, 1, Rate, wav));

        const string Path = "scratch_sound_file_preview.wav";
        Assert.True(FileSystem.WriteFile(Path, [.. wav]).IsOk);
        try
        {
            using TaskPool tasks = new TaskPool(1);
            SoundFilePreview preview = new SoundFilePreview(Path, null, tasks, null);
            int changed = 0;
            preview.SetOnChanged(() => changed++);

            // Still reading.
            Assert.False(preview.HasSound);
            Assert.Empty(preview.Facts);
            tasks.Finish();
            Assert.Equal(1, changed);
            Assert.True(preview.HasSound);
            Assert.False(preview.Waveform.Peaks.IsEmpty);

            IReadOnlyList<string> facts = preview.Facts;
            Assert.Equal(3, facts.Count);
            Assert.Equal("1.00 s", facts[0]);
            Assert.Equal("Mono, 8000 Hz", facts[1]);
            Assert.Equal("Peak -6.0 dB", facts[2]);

            // No engine here: Play says so and nothing follows.
            Assert.False(preview.Play());
            Assert.Equal("No audio engine", preview.State);
            preview.Stop();
            Assert.Equal("Stopped", preview.State);
            Assert.True(preview.Waveform.Playhead < 0.0f);
            preview.StopReading();

            SoundFilePreview missing = new SoundFilePreview(
                "scratch_sound_file_preview_missing.wav", null, tasks, null);
            tasks.Finish();
            Assert.False(missing.HasSound);
            Assert.Empty(missing.Facts);
            missing.StopReading();
        }
        finally
        {
            _ = FileSystem.DeleteFile(Path);
        }
    }

    [Fact]
    public void TheTrimShadesTheTailItCutsAndNormalizeScalesTheBarsAsTheSettingsChange()
    {
        // One second of mono 8 kHz at half scale, then half a second of silence.
        List<short> samples = [.. HalfScale(Rate)];
        for (uint i = 0; i < (Rate / 2); i++)
        {
            samples.Add(0);
        }

        short[] all = [.. samples];
        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(all, 1, Rate, wav));

        const string Path = "scratch_sound_file_preview_settings.wav";
        Assert.True(FileSystem.WriteFile(Path, [.. wav]).IsOk);
        try
        {
            AudioImportOptions options = new AudioImportOptions();
            using TaskPool tasks = new TaskPool(1);
            SoundFilePreview preview = new SoundFilePreview(Path, options, tasks, null);
            tasks.Finish();
            Assert.True(preview.HasSound);

            // Off: the waveform as it is.
            Assert.Equal(1.0f, preview.Waveform.CutFrom);
            Assert.Equal(1.0f, preview.Waveform.Gain);

            // On: the trim keeps what the cook keeps of 12000 frames, and Normalize lifts half
            // scale to -1 dBFS.
            options.TrimTrailingSilence = true;
            options.Normalize = true;
            preview.OnSettingsChanged();

            int kept = AudioEdits.AudibleFrames(all, 1, Rate);

            // The silence cut, the sound kept.
            Assert.True(kept > 8000);
            Assert.True(kept < 12000);
            Assert.True(System.Math.Abs(preview.Waveform.CutFrom - (kept / 12000.0f)) < 0.001f);
            Assert.True(System.Math.Abs(
                preview.Waveform.Gain - (0.891f * 32767.0f / 16384.0f)) < 0.001f);

            // Off again: as it is.
            options.Normalize = false;
            preview.OnSettingsChanged();
            Assert.Equal(1.0f, preview.Waveform.Gain);

            // The trim still on.
            Assert.True(preview.Waveform.CutFrom < 1.0f);
            Assert.False(preview.AsImported);
            preview.SetAsImported(true);
            Assert.True(preview.AsImported);
            preview.StopReading();
        }
        finally
        {
            _ = FileSystem.DeleteFile(Path);
        }
    }

    [Fact]
    public void APeakIsSaidInDecibelsAndSilenceAsSilent()
    {
        Assert.Equal("Peak 0.0 dB", SoundFilePreview.PeakText(1.0f));
        Assert.Equal("Peak -6.0 dB", SoundFilePreview.PeakText(0.5f));
        Assert.Equal("Silent", SoundFilePreview.PeakText(0.0f));
    }

    /// `frames` of mono square wave at half scale.
    private static short[] HalfScale(uint frames)
    {
        short[] samples = new short[frames];
        for (uint i = 0; i < frames; i++)
        {
            samples[i] = (short)(((i % 8) < 4) ? 16384 : -16384);
        }

        return samples;
    }
}
