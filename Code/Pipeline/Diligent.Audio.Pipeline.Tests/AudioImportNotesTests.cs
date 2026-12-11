using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Diligent.Core.IO;
using Diligent.Pipeline.Importer;
using Xunit;

namespace Diligent.Audio.Pipeline.Tests;

/// What each of the audio import's settings says it will do to the sound at hand, from the facts its
/// importer reads on a worker, or why it cannot apply.
public sealed class AudioImportNotesTests
{
    [Fact]
    public void EachSettingSaysWhatItDoesToThisSoundOrWhyItCannotApply()
    {
        // One second of mono 8 kHz at half scale, then half a second of silence.
        const uint Rate = 8000;
        List<short> samples = [];
        for (uint i = 0; i < Rate; i++)
        {
            samples.Add((short)(((i % 8) < 4) ? 16384 : -16384));
        }

        for (uint i = 0; i < Rate / 2; i++)
        {
            samples.Add(0);
        }

        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(CollectionsMarshal.AsSpan(samples), 1, Rate, wav));
        string path = "scratch_audio_import_notes.wav";
        try
        {
            Assert.True(FileSystem.WriteFile(path, CollectionsMarshal.AsSpan(wav)).IsOk);

            AudioFileImporter importer = new AudioFileImporter();
            Assert.True(importer.WantsWorkerPrepare);
            object? prepared = importer.PrepareOnWorker(path);
            Assert.NotNull(prepared);
            ImportOptions? options = importer.CreateOptions();
            Assert.NotNull(options);

            Note(importer, path, options, prepared, "Force mono", out _, out string reason);
            Assert.Equal("It is mono already", reason);

            // The trim keeps the last audible frame (8000) and a 10 ms pad: it cuts 3920 of 12000
            // frames.
            Note(importer, path, options, prepared, "Trim trailing silence", out string effect,
                out reason);
            Assert.Equal("Cuts 0.49 s from the end", effect);
            Assert.Equal(string.Empty, reason);

            // Half scale up to -1 dBFS.
            Note(importer, path, options, prepared, "Normalize", out effect, out reason);
            Assert.Equal("+5.0 dB", effect);

            // Short, small and with no loop points of its own: nothing to say.
            Note(importer, path, options, prepared, "Stream", out effect, out reason);
            Assert.Equal(string.Empty, effect);
            Assert.Equal(string.Empty, reason);
            Note(importer, path, options, prepared, "Loop", out effect, out reason);
            Assert.Equal(string.Empty, effect);
            Assert.Equal(string.Empty, reason);

            // Without the facts (a headless import), nothing to say either.
            Note(importer, path, options, null, "Force mono", out effect, out reason);
            Assert.Equal(string.Empty, reason);
        }
        finally
        {
            _ = FileSystem.DeleteFile(path);
        }
    }

    /// The trim and the normalize count by AudioEdits, so the note and the cook agree.
    [Fact]
    public void TheTrimKeepsTheLastAudibleFrameAndAPadAndThePeakIsTheLoudestMagnitude()
    {
        short[] mono = [0, 2000, -3000, 10, 0, 0, 0, 0];
        Assert.Equal(4, AudioEdits.AudibleFrames(mono, 1, 100));
        Assert.Equal(3000, AudioEdits.Peak(mono));
        short[] silent = [0, 0, 0, 0];
        Assert.Equal(1, AudioEdits.AudibleFrames(silent, 2, 100));
        Assert.Equal(0, AudioEdits.Peak(silent));
    }

    private static void Note(AudioFileImporter importer, string path, ImportOptions options,
        object? prepared, string label, out string outEffect, out string outReason)
    {
        Assert.True(options.FindSetting(label, out FieldInfo? setting));
        Assert.NotNull(setting);
        importer.DescribeSetting(path, options, prepared, setting, out outEffect, out outReason);
    }
}
