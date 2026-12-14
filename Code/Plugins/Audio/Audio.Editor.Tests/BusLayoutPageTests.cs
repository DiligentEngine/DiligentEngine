using System;
using System.Collections.Generic;
using System.Text;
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

/// The bus layout's rules (the cycle guard, the tree, adding, removing, renaming and moving a bus)
/// as pure functions over the asset, the assets round-tripping through the pages' undo snapshot, and
/// the page over its markup with no host: its tree, the chosen bus's rows, an edit one undo step.
public class BusLayoutPageTests
{
    [Fact]
    public void WouldCycleCatchesDirectAndTransitiveCycles()
    {
        AudioBusLayoutAsset asset = new AudioBusLayoutAsset();

        // A -> B -> C (parents point up the chain).
        asset.Custom[0].Name = "A";
        asset.Custom[0].Parent = "B";
        asset.Custom[1].Name = "B";
        asset.Custom[1].Parent = "C";
        asset.Custom[2].Name = "C";
        asset.Custom[2].Parent = "Master";

        // C under A closes the loop (transitively), under B likewise; under a fixed bus never.
        Assert.True(BusLayoutModel.WouldCycle(asset, 2, "A"));
        Assert.True(BusLayoutModel.WouldCycle(asset, 2, "B"));
        Assert.False(BusLayoutModel.WouldCycle(asset, 2, "Effects"));
        Assert.False(BusLayoutModel.WouldCycle(asset, 2, "Master"));

        // A under itself is the direct case; under an unused name no slot resolves.
        Assert.True(BusLayoutModel.WouldCycle(asset, 0, "A"));
        Assert.False(BusLayoutModel.WouldCycle(asset, 0, "Nope"));
    }

    /// The layout and the cue round-trip through the pages' undo snapshot (ObjectSnapshot): every
    /// field an undo restores.
    [Fact]
    public void TheLayoutAndTheCueRoundTripThroughTheUndoSnapshot()
    {
        AudioPipeline.RegisterAll();

        AudioBusLayoutAsset a = new AudioBusLayoutAsset();
        a.Music.Volume = 0.3f;
        a.Effects.LowpassHz = 1500.0f;
        a.Custom[0].Name = "drums";
        a.Custom[0].Parent = "Effects";
        a.Custom[0].Bus.LowpassHz = 1200.0f;
        a.Custom[0].Bus.ReverbWet = 0.4f;

        List<byte> bytes = [];
        ObjectSnapshot.Take(a, bytes);

        AudioBusLayoutAsset b = new AudioBusLayoutAsset();
        Assert.True(ObjectSnapshot.Restore(b, [.. bytes]));
        Assert.True(System.Math.Abs(b.Music.Volume - 0.3f) < 1e-5f);
        Assert.True(System.Math.Abs(b.Effects.LowpassHz - 1500.0f) < 1e-3f);
        Assert.Equal("drums", b.Custom[0].Name);
        Assert.Equal("Effects", b.Custom[0].Parent);
        Assert.True(System.Math.Abs(b.Custom[0].Bus.LowpassHz - 1200.0f) < 1e-3f);
        Assert.True(System.Math.Abs(b.Custom[0].Bus.ReverbWet - 0.4f) < 1e-5f);

        SoundCueAsset cue = new SoundCueAsset();
        cue.Slots[0].ClipId = new Guid(0x11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x22);
        cue.Slots[2].ClipId = new Guid(0x33, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x44);
        cue.Slots[0].Weight = 2.5f;
        cue.Mode = 2;
        cue.PitchMin = 0.9f;
        cue.VolumeMax = 0.8f;

        bytes.Clear();
        ObjectSnapshot.Take(cue, bytes);

        SoundCueAsset read = new SoundCueAsset();
        Assert.True(ObjectSnapshot.Restore(read, [.. bytes]));
        Assert.Equal(cue.Slots[0].ClipId, read.Slots[0].ClipId);
        Assert.Equal(Guid.Empty, read.Slots[1].ClipId);
        Assert.Equal(cue.Slots[2].ClipId, read.Slots[2].ClipId);
        Assert.True(System.Math.Abs(read.Slots[0].Weight - 2.5f) < 1e-5f);
        Assert.Equal(2, read.Mode);
        Assert.True(System.Math.Abs(read.PitchMin - 0.9f) < 1e-5f);
        Assert.True(System.Math.Abs(read.VolumeMax - 0.8f) < 1e-5f);
    }

    [Fact]
    public void TheTreeEachCustomBusUnderItsParent()
    {
        AudioBusLayoutAsset asset = new AudioBusLayoutAsset();
        FillLayout(asset);
        Assert.Equal(
            "Master | .Effects | ..Footsteps | ...Steps | .Music | ..Ambience | .UI",
            TreeOf(asset));

        // A parent no bus has is Master, as the cook takes it.
        asset.Custom[1].Parent = "Nowhere";
        Assert.Equal(
            "Master | .Effects | ..Footsteps | ...Steps | .Music | .UI | .Ambience",
            TreeOf(asset));

        // Buses under each other in a loop are reached from no fixed bus: shown under Master all
        // the same.
        asset.Custom[0].Parent = "Steps";
        Assert.True(BusLayoutModel.HasBusCycle(asset));
        Assert.Equal("Master | .Effects | .Music | .UI | .Ambience | .Footsteps | .Steps",
            TreeOf(asset));
    }

    [Fact]
    public void AddedInTheFirstFreeSlotRemovedWithChildrenToMasterRenamedWithChildrenFollowing()
    {
        AudioBusLayoutAsset asset = new AudioBusLayoutAsset();
        FillLayout(asset);
        Assert.Equal(3, BusLayoutModel.AddBus(asset));
        Assert.Equal("Bus 1", asset.Custom[3].Name);
        Assert.Equal("Master", asset.Custom[3].Parent);

        Assert.True(BusLayoutModel.RenameBus(asset, 0, "Feet"));

        // Its child followed.
        Assert.Equal("Feet", asset.Custom[2].Parent);

        // A fixed bus's, another's, an empty one: refused.
        Assert.False(BusLayoutModel.RenameBus(asset, 0, "Music"));
        Assert.False(BusLayoutModel.RenameBus(asset, 0, "Ambience"));
        Assert.False(BusLayoutModel.RenameBus(asset, 0, string.Empty));
        Assert.Equal("Feet", asset.Custom[0].Name);

        // Its own child: a loop.
        Assert.False(BusLayoutModel.ReparentBus(asset, 0, "Steps"));
        Assert.True(BusLayoutModel.ReparentBus(asset, 2, "Ambience"));
        Assert.Equal("Ambience", asset.Custom[2].Parent);

        // Ambience may move under the four fixed buses, Feet and Bus 1: not itself, not Steps under
        // it.
        List<string> choices = [];
        BusLayoutModel.BusParentChoices(asset, 1, choices);
        Assert.Equal(6, choices.Count);

        // Ambience: Steps under it moves to Master.
        BusLayoutModel.RemoveBus(asset, 1);
        Assert.Equal(string.Empty, asset.Custom[1].Name);
        Assert.Equal("Master", asset.Custom[2].Parent);
    }

    [Fact]
    public void RegisteredBesideTheClipAndTheCue()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        AudioEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(AudioBusLayoutAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(AudioBusLayoutAsset), found.PrimaryType);
    }

    [Fact]
    public void ItsTreeTheChosenBussRowsAFixedOnesSettingsACustomOnesNameAndParentToo()
    {
        using Bed bed = new Bed();
        AudioBusLayoutEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.Equal("Master\n  Effects\n    Footsteps\n      Steps\n  Music\n    Ambience\n  UI",
            page.Tree());

        // Master.
        Assert.Equal(0, page.Selected.Fixed);
        Assert.False(page.BusRows!.FindInfo("name")!.Visible);
        Assert.True(System.Math.Abs(FloatOf(page.EffectRows("Mix")!, "volume") - 1.0) < 1e-5);

        // A section per group.
        Assert.NotNull(page.EffectRows("Reverb")!.FindInfo("reverbWet"));

        // Footsteps.
        page.Select(BusRef.OfSlot(0));
        Assert.True(page.BusRows.FindInfo("name")!.Visible);
        Assert.Equal("Footsteps", page.BusRows.GetValue("name", 0).AsString);

        PropertyInfo? parent = page.BusRows.FindInfo("parent");
        Assert.NotNull(parent);

        // The four fixed and Ambience: not itself, not Steps under it.
        Assert.Equal(5, parent.Choices.Count);
        Assert.Equal("Effects",
            parent.Choices[(int)page.BusRows.GetValue("parent", 0).AsInt].Name);
        page.OnClose();
    }

    [Fact]
    public void ASettingARenameAndAMoveEachOneUndoStepABusAddedAndRemoved()
    {
        using Bed bed = new Bed();
        AudioBusLayoutEditorPage page = bed.Open();

        // Footsteps.
        page.Select(BusRef.OfSlot(0));
        page.EditRow(page.EffectRows("Reverb")!, "reverbWet", new Variant(0.5));

        AudioBusLayoutAsset? layout = page.AssetObject as AudioBusLayoutAsset;
        Assert.NotNull(layout);
        Assert.True(System.Math.Abs(layout.Custom[0].Bus.ReverbWet - 0.5f) < 1e-5f);
        Assert.True(page.IsDirty);

        page.EditRow(page.BusRows!, "name", new Variant("Feet"));

        // Steps followed.
        Assert.Equal("Feet", layout.Custom[2].Parent);
        Assert.Equal("Master\n  Effects\n    Feet\n      Steps\n  Music\n    Ambience\n  UI",
            page.Tree());

        // A fixed bus's: refused.
        page.EditRow(page.BusRows!, "name", new Variant("Music"));
        Assert.Equal("Feet", layout.Custom[0].Name);

        // Moved under Music (its index among the choices offered).
        PropertyInfo? parent = page.BusRows!.FindInfo("parent");
        Assert.NotNull(parent);

        long music = -1;
        for (int i = 0; i < parent.Choices.Count; i++)
        {
            if (parent.Choices[i].Name == "Music")
            {
                music = i;
            }
        }

        Assert.True(music >= 0);
        page.EditRow(page.BusRows, "parent", new Variant(music));
        Assert.Equal("Master\n  Effects\n  Music\n    Feet\n      Steps\n    Ambience\n  UI",
            page.Tree());

        // The move, the rename, the setting.
        page.Commands.Undo();
        page.Commands.Undo();
        page.Commands.Undo();
        Assert.Equal("Footsteps", layout.Custom[0].Name);
        Assert.True(System.Math.Abs(layout.Custom[0].Bus.ReverbWet) < 1e-5f);

        Assert.True(page.AddBus());
        Assert.Equal(3, page.Selected.Slot);
        Assert.Equal("Bus 1", layout.Custom[3].Name);
        Assert.True(page.RemoveSelected());
        Assert.Equal(string.Empty, layout.Custom[3].Name);

        // Master chosen again.
        Assert.Equal(0, page.Selected.Fixed);
        page.Commands.Undo();
        Assert.Equal("Bus 1", layout.Custom[3].Name);
        page.OnClose();
    }

    /// Footsteps under Effects with Steps under it, and Ambience under Music.
    private static void FillLayout(AudioBusLayoutAsset asset)
    {
        asset.Custom[0].Name = "Footsteps";
        asset.Custom[0].Parent = "Effects";
        asset.Custom[1].Name = "Ambience";

        // A fixed bus's name in any case.
        asset.Custom[1].Parent = "music";
        asset.Custom[2].Name = "Steps";
        asset.Custom[2].Parent = "Footsteps";
    }

    /// The tree as one line ("Master | .Effects | ..Footsteps").
    private static string TreeOf(AudioBusLayoutAsset asset)
    {
        List<BusRow> rows = [];
        BusLayoutModel.BusTree(asset, rows);

        StringBuilder text = new StringBuilder();
        foreach (BusRow row in rows)
        {
            if (text.Length != 0)
            {
                _ = text.Append(" | ");
            }

            for (int d = 0; d < row.Depth; d++)
            {
                _ = text.Append('.');
            }

            _ = text.Append(row.Name);
        }

        return text.ToString();
    }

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

    /// A project with the layout above ("Mixer").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_bus_layout_page_project";

        internal Bed()
        {
            AudioPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Mixer = Project.SourceDb.RootGroup.CreateInstance("Mixer",
                typeof(AudioBusLayoutAsset).FullName!)!;
            Assert.NotNull(Mixer);

            AudioBusLayoutAsset asset = new AudioBusLayoutAsset();
            FillLayout(asset);
            Assert.True(Mixer.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Mixer { get; }

        /// The page over the layout.
        internal AudioBusLayoutEditorPage Open() =>
            new AudioBusLayoutEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, Mixer);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
