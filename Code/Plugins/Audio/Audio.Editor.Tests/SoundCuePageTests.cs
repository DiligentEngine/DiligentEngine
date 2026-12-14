using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Audio.Tests;

/// The sound cue page over its markup (in the package's Data/Editor/SoundCuePage.xml) and a scratch
/// project, with no host (no audio engine: nothing plays): the cue's rows, its variants a list as
/// every page's, a cue with no clip said so; Add makes a variant to fill, its clip picked joins the
/// cue, removed and moved; how it picks and its ranges; each change to the cue one undo step.
public class SoundCuePageTests
{
    [Fact]
    public void RegisteredForTheCueBesideTheClip()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        AudioEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(SoundCueAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(SoundCueAsset), found.PrimaryType);
    }

    [Fact]
    public void TheVariantsAListAsEveryPagesEachAClipAndItsWeightNoClipSaidSo()
    {
        using Bed bed = new Bed();
        SoundCueEditorPage page = bed.Open(bed.Steps);
        Assert.False(page.LoadFailed);
        Assert.Equal(2, page.VariantCount);

        PropertyInfo? list = page.VariantRows!.FindInfo("variants");
        Assert.NotNull(list);
        Assert.Equal(PropertyKind.List, list.Kind);
        Assert.Equal(8u, list.MaxCount);
        Assert.Equal("left | right", Clips(page, bed));
        Assert.True(System.Math.Abs(
            FloatOf(page.VariantRows, "variants.1.weight") - 3.0) < 1e-5);

        List<PropertyInfo> fields = [];
        page.VariantRows.GetProperties("variants.0", fields);
        Assert.Equal(2, fields.Count);
        Assert.Equal(typeof(AudioClip), fields[0].ReferenceType);
        Assert.Equal("slider", page.CueRows!.FindInfo("pitchMax")!.Hint);
        Assert.Equal(string.Empty, page.Notice("empty"));

        // No audio engine here.
        Assert.False(page.CanPlay);

        ButtonBase? play = page.Content.FindElement("cue-play") as ButtonBase;
        Assert.NotNull(play);

        // Play shows Pause while it plays.
        Assert.Equal("Editor/Icons/pause.svg", play.CheckedIcon);
        page.OnClose();

        SoundCueEditorPage empty = bed.Open(bed.Hush);
        Assert.Equal(0, empty.VariantRows!.ElementCount("variants", 0));
        Assert.NotEqual(string.Empty, empty.Notice("empty"));
        empty.OnClose();
    }

    [Fact]
    public void AddMakesAVariantToFillItsClipPickedJoinsTheCueRemovedAndMovedEachOneUndoStep()
    {
        using Bed bed = new Bed();
        SoundCueEditorPage page = bed.Open(bed.Steps);

        // Add, as the list's button: a variant with no clip yet, the cue unchanged.
        Assert.True(page.VariantRows!.EditList("variants",
            new ListEdit(ListEdit.ListOp.Insert, 2)));
        Assert.Equal("left | right | -", Clips(page, bed));
        Assert.Equal(2, page.VariantCount);
        Assert.False(page.Commands.CanUndo);

        // Its clip picked: it joins the cue, one step.
        page.EditRow(page.VariantRows, "variants.2.clip", new Variant(bed.Third.ToString()));
        Assert.Equal(3, page.VariantCount);
        Assert.Equal("left | right | third", Clips(page, bed));
        Assert.True(page.IsDirty);

        // Moved, as an element's grip does: the cue's order with it.
        Assert.True(page.VariantRows.EditList("variants",
            new ListEdit(ListEdit.ListOp.Move, 2, 0)));
        Assert.Equal("third | left | right", Clips(page, bed));

        SoundCueAsset? cue = page.AssetObject as SoundCueAsset;
        Assert.NotNull(cue);
        Assert.Equal(bed.Third, cue.Slots[0].ClipId);

        // Right's weight went with it.
        Assert.True(System.Math.Abs(cue.Slots[2].Weight - 3.0f) < 1e-5f);

        // Removed, as an element's menu does.
        Assert.True(page.VariantRows.EditList("variants",
            new ListEdit(ListEdit.ListOp.Remove, 1)));
        Assert.Equal("third | right", Clips(page, bed));
        Assert.Equal(2, page.VariantCount);

        // The removal.
        page.Commands.Undo();
        Assert.Equal("third | left | right", Clips(page, bed));

        // The move.
        page.Commands.Undo();
        Assert.Equal("left | right | third", Clips(page, bed));

        // The pick.
        page.Commands.Undo();
        Assert.Equal(2, page.VariantCount);
        page.OnClose();
    }

    [Fact]
    public void HowItPicksAndItsRangesEachOneUndoStep()
    {
        using Bed bed = new Bed();
        SoundCueEditorPage page = bed.Open(bed.Steps);
        page.EditRow(page.CueRows!, "mode", new Variant(2L));
        page.EditRow(page.CueRows!, "pitchMax", new Variant(1.25));

        SoundCueAsset? cue = page.AssetObject as SoundCueAsset;
        Assert.NotNull(cue);
        Assert.Equal(2, cue.Mode);
        Assert.True(System.Math.Abs(cue.PitchMax - 1.25f) < 1e-5f);

        page.Commands.Undo();
        Assert.True(System.Math.Abs(cue.PitchMax - 1.0f) < 1e-5f);
        Assert.Equal(2, cue.Mode);
        page.Commands.Undo();
        Assert.Equal(0, cue.Mode);
        page.OnClose();
    }

    /// The clip's and the cue's factories make their pages with the one source's services (the
    /// markup here): the cue's no longer asks the clip's.
    [Fact]
    public void TheClipAndCueFactoriesMakeTheirPagesWithTheOneSourcesServices()
    {
        AssetPageServicesSource source = new AssetPageServicesSource(
            () => new AssetPageServices { LoadMarkup = LoadMarkup });

        using Bed bed = new Bed();
        AudioEditor.Register(bed.Context, source);

        IEditorPageFactory? cueFactory = bed.Context.Pages.FindFactory(typeof(SoundCueAsset));
        Assert.NotNull(cueFactory);

        SoundCueEditorPage? cue =
            cueFactory.CreatePage(bed.Context, bed.Steps) as SoundCueEditorPage;
        Assert.NotNull(cue);

        // The cue's page made with the source's markup.
        Assert.NotNull(cue.Content);

        IEditorPageFactory? clipFactory =
            bed.Context.Pages.FindFactory(typeof(AudioClipAsset));
        Assert.NotNull(clipFactory);

        AudioClipEditorPage? clip =
            clipFactory.CreatePage(bed.Context, bed.Steps) as AudioClipEditorPage;
        Assert.NotNull(clip);

        // The clip's too.
        Assert.NotNull(clip.Content);
        cue.OnClose();
        clip.OnClose();
    }

    /// The variants' clips as the list shows them ("left | right | -" with one to fill).
    private static string Clips(SoundCueEditorPage page, Bed bed)
    {
        int count = page.VariantRows!.ElementCount("variants", 0);
        StringBuilder shown = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string text = TextOf(page.VariantRows,
                string.Create(CultureInfo.InvariantCulture, $"variants.{i}.clip"));
            if (shown.Length != 0)
            {
                _ = shown.Append(" | ");
            }

            if (text == bed.Left.ToString())
            {
                _ = shown.Append("left");
            }
            else if (text == bed.Right.ToString())
            {
                _ = shown.Append("right");
            }
            else if (text == bed.Third.ToString())
            {
                _ = shown.Append("third");
            }
            else
            {
                _ = shown.Append('-');
            }
        }

        return shown.ToString();
    }

    private static string TextOf(PropertyBag rows, string path) =>
        rows.GetValue(path, 0).AsString;

    private static double FloatOf(PropertyBag rows, string path) =>
        rows.GetValue(path, 0).AsFloat;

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

    /// A project with a cue ("Steps") whose first two slots hold clips, and one with none ("Hush").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_sound_cue_page_project";

        internal Bed()
        {
            AudioPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            string type = typeof(SoundCueAsset).FullName!;
            Steps = Project.SourceDb.RootGroup.CreateInstance("Steps", type)!;
            Hush = Project.SourceDb.RootGroup.CreateInstance("Hush", type)!;
            Assert.NotNull(Steps);
            Assert.NotNull(Hush);

            SoundCueAsset cue = new SoundCueAsset();
            Assert.True(Hush.WriteObject(cue).IsOk);
            cue.Slots[0].ClipId = Left;
            cue.Slots[1].ClipId = Right;
            cue.Slots[1].Weight = 3.0f;
            Assert.True(Steps.WriteObject(cue).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Steps { get; }

        internal Instance Hush { get; }

        internal Guid Left { get; } = new Guid(0x51, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

        internal Guid Right { get; } = new Guid(0x51, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);

        internal Guid Third { get; } = new Guid(0x51, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);

        /// The page over `instance`.
        internal SoundCueEditorPage Open(Instance instance) =>
            new SoundCueEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
