using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Audio.Tests;

/// The audio clip page over its markup (in the package's Data/Editor/AudioClipPage.xml) and a
/// scratch project, with no host (no audio engine: nothing plays): the source read into its
/// waveform and facts, the kit's transport over the playback actions, an option one undo step with
/// the audition following it, and a missing source said in the waveform's place.
public class AudioClipPageTests
{
    [Fact]
    public void RegisteredForTheClip()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        AudioEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(AudioClipAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(AudioClipAsset), found.PrimaryType);
    }

    [Fact]
    public void TheSourceReadIntoItsWaveformAndFactsTheTransportThePlaybackActions()
    {
        using Bed bed = new Bed();
        AudioClipEditorPage page = bed.Open(bed.Tone);
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Clip);
        Assert.Equal(2u, page.Clip.Channels);
        Assert.Equal(8000u, page.Clip.SampleRate);
        Assert.Equal(4000ul, page.Clip.FrameCount);
        Assert.NotNull(page.Waveform);
        Assert.Equal((int)AudioClipEditorPage.PeakBuckets, page.Waveform.Peaks.Length);

        // A loud tone throughout.
        Assert.True(page.Waveform.Peaks[0] > 0.5f);
        Assert.Equal("Stereo", page.Fact("Channels"));
        Assert.Equal("8000 Hz", page.Fact("Sample Rate"));
        Assert.Equal("0.50 s (4000 frames)", page.Fact("Length"));
        Assert.Equal("Stopped", page.State);

        // No audio engine here.
        Assert.False(page.CanPlay);
        Assert.False(page.IsPlaying);

        ButtonBase? play = page.Content.FindElement("audio-play") as ButtonBase;
        Assert.NotNull(play);

        // Play shows Pause while it plays.
        Assert.Equal("Editor/Icons/pause.svg", play.CheckedIcon);

        page.SetAuditionVolume(2.0f);

        // 0 to 1.
        Assert.True(System.Math.Abs(page.AuditionVolume - 1.0f) < 1e-5f);
        page.SetAuditionVolume(0.25f);
        Assert.True(System.Math.Abs(page.AuditionVolume - 0.25f) < 1e-5f);
        page.OnClose();
    }

    [Fact]
    public void AnOptionIsOneUndoStepAndTheAuditionFollowsIt()
    {
        using Bed bed = new Bed();
        AudioClipEditorPage page = bed.Open(bed.Tone);
        Assert.NotNull(page.Clip);
        Assert.False(page.Clip.Loop);

        page.Edit("Loop", new PropertyWrite(new Variant(true)));
        Assert.True(page.IsDirty);

        // The next play loops.
        Assert.True(page.Clip.Loop);
        page.Commands.Undo();
        Assert.False(page.Clip.Loop);
        page.OnClose();
    }

    [Fact]
    public void AMissingSourceSaidInTheWaveformsPlace()
    {
        using Bed bed = new Bed();
        AudioClipEditorPage page = bed.Open(bed.Gone);
        Assert.False(page.LoadFailed);
        Assert.Null(page.Clip);
        Assert.False(page.CanPlay);

        Node? empty = page.Content.FindElement("audio-empty");
        Node? stage = page.Content.FindElement("audio-stage");
        Assert.NotNull(empty);
        Assert.NotNull(stage);
        Assert.True(empty.Displayed);
        Assert.False(stage.Displayed);

        Label? why = page.Content.FindElement("audio-empty-text") as Label;
        Assert.NotNull(why);
        Assert.Equal("gone.wav is missing or did not decode.", why.Text);
        page.OnClose();
    }

    /// Markup under the data root or in a plugin's package, with the elements the editor's window
    /// registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        // In Data/, or in the plugin's package that holds it, as a host's data mount reads it.
        string path = PluginPackages.FindSourceDataFile(
            System.IO.Path.GetDirectoryName(data) ?? string.Empty, relative);
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk, relative);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A project with half a second of stereo at 8 kHz ("tone.wav") under a clip ("Tone"), and a
    /// clip over a file that is not there ("Gone").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_audio_clip_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it.
            AudioPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            // 4000 frames of two channels.
            short[] samples = new short[8000];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (short)((((i / 8) % 2) == 0) ? 20000 : -20000);
            }

            List<byte> wav = [];
            Assert.True(AudioCodec.EncodeWav(samples, 2, 8000, wav));
            Assert.True(FileSystem.WriteFile(
                CorePath.Join(Project.SourcesRoot(), "tone.wav"), [.. wav]).IsOk);

            string type = typeof(AudioClipAsset).FullName!;
            Tone = Project.SourceDb.RootGroup.CreateInstance("Tone", type)!;
            Gone = Project.SourceDb.RootGroup.CreateInstance("Gone", type)!;
            Assert.NotNull(Tone);
            Assert.NotNull(Gone);

            AudioClipAsset asset = new AudioClipAsset();
            asset.FileName.Set("tone.wav");
            Assert.True(Tone.WriteObject(asset).IsOk);
            asset.FileName.Set("gone.wav");
            Assert.True(Gone.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Tone { get; }

        internal Instance Gone { get; }

        /// The page over `instance`.
        internal AudioClipEditorPage Open(Instance instance) =>
            new AudioClipEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
