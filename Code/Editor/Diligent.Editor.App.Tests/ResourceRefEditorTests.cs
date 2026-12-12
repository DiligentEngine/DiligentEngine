using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// What a reference row points at in these tests: the type the services are asked about.
public class RefTestMesh
{
}

/// What stands for an asset type the builders' join names for RefTestMesh: its name is what is
/// asked.
public class RefTestMeshAsset
{
}

/// The source assets a project of the tests holds.
public class RefMeshAsset
{
}

public class RefSoundAsset
{
}

/// The inspector's asset reference on the property grid: a Reference row is an asset slot taking
/// the types its services name for what the reference points at, showing the asset's name and
/// glyph (None for nothing, "(missing)" for a dangling id, Mixed over objects that differ); a
/// pick, a drop and a clear are one write each; open and reveal name the asset; a read-only one
/// only opens; the context's table asks the builders' join (else takes the type itself) and routes
/// open and reveal; and the context's pick asks the asset picker for the slot's types and value, a
/// pick or None answering. Then a pick answered after the row was rebound to another property is
/// dropped, a read-only row is no drop target, a pick over a referenced asset opens with it
/// checked, the context's pick lights the current value once the asset picker opens it, and with
/// no project it gives up.
public class ResourceRefEditorTests
{
    private static readonly Guid Wood = new Guid(0x1234, 0x5678, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    private static readonly Guid Lost = new Guid(9, 9, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    [Fact]
    public void AReferenceRowIsASlotTakingTheTypesForItsTargetNoneThenTheAssetsNameAndGlyph()
    {
        Bed bed = new Bed();
        _ = bed.Add("mesh", Guid.Empty);
        _ = bed.Add("other", Lost);
        bed.Show();

        ResourceRefEditor mesh = bed.Editor("mesh");
        AssetPickerSlot slot = mesh.Slot;
        Assert.Equal(2, slot.AcceptedTypes.Count);
        Assert.Equal("ModelAsset", slot.AcceptedTypes[0]);
        Assert.Equal("MeshAsset", slot.AcceptedTypes[1]);
        Assert.Equal("Not set", slot.ShownName);
        Assert.False(slot.HasValue);
        Assert.True(slot.PickButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);

        AssetPickerSlot other = bed.Editor("other").Slot;
        Assert.Equal(ResourceRefEditor.MissingText, other.ShownName);
        Assert.True(other.ClearButton.Displayed, "dangling: still cleared");
        Assert.True(other.PickButton.Displayed, "dangling: still replaced");
        Assert.False(other.GlyphImage.Displayed);

        // A pick: over the row's types, one write, the slot showing the asset and its glyph.
        slot.Pick();
        Assert.NotNull(bed.Chosen);
        Assert.Equal(2, bed.PickedFrom.Count);
        Assert.Equal("ModelAsset", bed.PickedFrom[0]);
        Assert.Equal(Guid.Empty, bed.PickedOver);
        Assert.Equal(0, bed.Commits);

        bed.Chosen(Wood);
        bed.Root.UpdateLayout();
        Assert.Equal(1, bed.Commits);
        Assert.True(bed.TextIs("mesh", 0, Wood.ToString()));
        Assert.Equal(Wood, mesh.Current);
        Assert.Equal("Wood", slot.ShownName);
        Assert.Equal("Editor/Icons/Types/MeshAsset.svg", slot.GlyphImage.Source);
        Assert.True(slot.GlyphImage.HasClass("cat-rendering"));
        Assert.True(slot.GlyphImage.Displayed);

        // Picked again, it opens over what the row references now.
        slot.Pick();
        Assert.Equal(Wood, bed.PickedOver);
        Assert.Equal(1, bed.Commits);

        // Open and reveal name it; a clear is one write to nothing.
        Assert.True(slot.OpenButton.Displayed);
        Assert.True(slot.RevealButton.Displayed);
        Assert.True(slot.OpenButton.HandleActivate());
        Assert.True(slot.RevealButton.HandleActivate());
        Assert.Single(bed.Opened);
        Assert.Equal(Wood, bed.Opened[0]);
        Assert.Single(bed.Revealed);
        Assert.Equal(Wood, bed.Revealed[0]);
        Assert.Equal(1, bed.Commits);
        Assert.True(slot.ClearButton.HandleActivate());
        bed.Root.UpdateLayout();
        Assert.Equal(2, bed.Commits);
        Assert.True(bed.TextIs("mesh", 0, string.Empty));
        Assert.Equal(Guid.Empty, mesh.Current);
        Assert.Equal("Not set", slot.ShownName);
        Assert.False(slot.GlyphImage.Displayed);
    }

    [Fact]
    public void ADroppedAssetIsOneWriteAReadOnlyOneOnlyOpensObjectsThatDifferAreMixed()
    {
        Bed bed = new Bed(2);
        _ = bed.Add("mesh", Guid.Empty);
        bed.Add("fixed", Wood).ReadOnly = true;
        _ = bed.Add("both", Guid.Empty);
        bed.Bag.SetValue("both", 1, new Variant(Wood.ToString()));
        bed.Show();

        // A drop goes through the slot's drop target, the same write as a pick.
        AssetPickerSlot node = bed.Editor("mesh").Slot;
        Rect at = node.ScreenBounds;
        Float2 over = new Float2(at.X + 10.0f, at.Y + (at.Height * 0.5f));

        DragRequest request = new DragRequest();
        AssetDrag.Payload(Wood, "MeshAsset", "Wood", request.Payload);
        _ = bed.D.InjectMouseMove(over);
        bed.D.StartDrag(bed.Source, request);
        bed.D.RequeryDrag();
        Assert.Equal("Use Wood", bed.D.DropReason);
        _ = bed.D.InjectMouseUp(over, MouseButton.Left);
        bed.Root.UpdateLayout();
        Assert.Equal(1, bed.Commits);
        Assert.True(bed.TextIs("mesh", 0, Wood.ToString()));
        Assert.True(bed.TextIs("mesh", 1, Wood.ToString()), "each object");

        // Read only: it shows and opens, and neither picks, clears nor takes a drop.
        AssetPickerSlot fixedSlot = bed.Editor("fixed").Slot;
        Assert.Equal("Wood", fixedSlot.ShownName);
        Assert.False(fixedSlot.PickButton.Displayed);
        Assert.False(fixedSlot.ClearButton.Displayed);
        Assert.True(fixedSlot.OpenButton.Displayed);
        Assert.True(fixedSlot.OpenButton.HandleActivate());
        Assert.Single(bed.Opened);
        Assert.Equal(Wood, bed.Opened[0]);

        at = fixedSlot.ScreenBounds;
        over = new Float2(at.X + 10.0f, at.Y + (at.Height * 0.5f));

        DragRequest again = new DragRequest();
        AssetDrag.Payload(Lost, "MeshAsset", "Brick", again.Payload);
        _ = bed.D.InjectMouseMove(over);
        bed.D.StartDrag(bed.Source, again);
        bed.D.RequeryDrag();
        Assert.NotSame(fixedSlot, bed.D.DropTarget);
        _ = bed.D.InjectMouseUp(over, MouseButton.Left);
        bed.Root.UpdateLayout();
        Assert.Equal(1, bed.Commits);
        Assert.True(bed.TextIs("fixed", 0, Wood.ToString()));

        // Objects that differ: Mixed, cleared to one, but neither opened nor revealed (which
        // one?).
        AssetPickerSlot both = bed.Editor("both").Slot;
        Assert.Equal(Toolkit.MixedValueText(), both.ShownName);
        Assert.Equal(Guid.Empty, bed.Editor("both").Current);
        Assert.False(both.OpenButton.Displayed, "which one?");
        Assert.False(both.RevealButton.Displayed);
        Assert.True(both.ClearButton.Displayed);
        Assert.True(both.PickButton.Displayed);
    }

    /// Rows are pooled: a pick answered after its row was rebound to another property lands
    /// nowhere, rather than on the property the row shows now.
    [Fact]
    public void APickAnsweredAfterTheRowWasReboundIsDropped()
    {
        Bed bed = new Bed();
        _ = bed.Add("mesh", Guid.Empty);
        _ = bed.Add("other", Guid.Empty);
        bed.Show();

        ResourceRefEditor mesh = bed.Editor("mesh");
        mesh.Slot.Pick();
        Assert.NotNull(bed.Chosen);

        // The row now shows "other", as a pooled row does after a scroll or a rebuild.
        PropertyValue value = bed.Grid.ReadPropertyValue("other", PropertyKind.Reference);
        mesh.Bind(bed.Grid, "other", bed.Bag.FindInfo("other")!, value);
        Assert.Equal("other", mesh.Path);

        bed.Chosen(Wood);
        bed.Root.UpdateLayout();
        Assert.Equal(0, bed.Commits);
        Assert.True(bed.TextIs("other", 0, string.Empty));
        Assert.True(bed.TextIs("mesh", 0, string.Empty));
    }

    [Fact]
    public void TheContextsTableAsksTheBuildersJoinForTheTypesAndRoutesOpenAndReveal()
    {
        EditorContext context = new EditorContext();
        EditorIcons icons = new EditorIcons(path => false);
        context.SourceAssetTypesOf = (product, outAssets) =>
        {
            if (product == typeof(RefTestMesh))
            {
                outAssets.Add(typeof(RefTestMeshAsset));
            }
        };

        List<Guid> opened = [];
        List<Guid> revealed = [];
        context.OpenAsset = opened.Add;
        context.RevealAsset = revealed.Add;

        ResourceRefServices services = ResourceRefServices.From(context, icons, null);

        List<string> types = [];
        services.AcceptedTypes!(typeof(RefTestMesh), types);
        Assert.Single(types);
        Assert.Equal("RefTestMeshAsset", types[0]);

        // No builder makes it: a source type named itself.
        types.Clear();
        services.AcceptedTypes(typeof(float), types);
        Assert.Single(types);
        Assert.Equal(typeof(float).Name, types[0]);

        Guid one = new Guid(1, 2, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        Guid two = new Guid(3, 4, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        ResourceRefShown shown = new ResourceRefShown();
        Assert.False(services.Describe!(one, shown), "no project: nothing is there");
        Assert.Null(services.Pick);
        services.Open!(one);
        services.Reveal!(two);
        Assert.Single(opened);
        Assert.Equal(one, opened[0]);
        Assert.Single(revealed);
        Assert.Equal(two, revealed[0]);

        // Unwired, the join names nothing: the type itself, as when no builder makes it.
        context.SourceAssetTypesOf = null;
        types.Clear();
        services.AcceptedTypes(typeof(RefTestMesh), types);
        Assert.Single(types);
        Assert.Equal("RefTestMesh", types[0]);
    }

    [Fact]
    public void TheContextsPickAsksTheAssetPickerForTheSlotsTypesAndValueAPickOrNoneAnswers()
    {
        const string Dir = "scratch_resource_ref_project";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        Assert.True(EditorProject.Create(Dir, "Refs").IsOk);

        EditorProject? project = EditorProject.Open(Dir);
        Assert.NotNull(project);
        try
        {
            string meshName = typeof(RefMeshAsset).FullName!;
            Group top = project.SourceDb.RootGroup;
            Instance? crate = top.CreateInstance("Crate", meshName);

            Group? town = top.CreateGroup("Town");
            Assert.NotNull(town);

            Instance? barrel = town.CreateInstance("Barrel", meshName);
            Assert.NotNull(town.CreateInstance("Bell", typeof(RefSoundAsset).FullName!));
            Assert.NotNull(crate);
            Assert.NotNull(barrel);

            EditorContext context = new EditorContext();
            context.SetProject(project);

            EditorIcons icons = new EditorIcons(path => false);
            AssetPickRequest? opened = null;
            ResourceRefServices services = ResourceRefServices.From(context, icons,
                shown => opened = shown);
            Assert.NotNull(services.Pick);

            List<Guid> chosen = [];

            // The slot's types are the builders' short names; the instances name theirs in full.
            string[] meshes = ["RefMeshAsset"];
            services.Pick(meshes, crate.Id, chosen.Add);
            Assert.NotNull(opened);
            Assert.Single(opened.Types);
            Assert.Equal("RefMeshAsset", opened.Types[0]);
            Assert.Equal(crate.Id, opened.Current);
            Assert.NotNull(opened.Chosen);
            opened.Chosen(barrel.Id);

            // A clear.
            opened.Chosen(Guid.Empty);
            Assert.Equal(2, chosen.Count);
            Assert.Equal(barrel.Id, chosen[0]);
            Assert.Equal(Guid.Empty, chosen[1]);

            // Opened in the asset picker, the current value lit; its close answers nothing.
            SceneRoot root = GuiFixtures.NewScene(900.0f, 600.0f);
            root.UpdateLayout();

            AssetPickerWindow picker = new AssetPickerWindow(
                new AssetPickerServices { Context = context },
                MarkupFixtures.LoadMarkup(AssetPickerWindow.MarkupPath));
            services.Pick(meshes, barrel.Id, chosen.Add);

            AssetPickRequest asked = opened;
            opened = null;
            Assert.True(picker.Open(root, asked));
            root.UpdateLayout();
            Assert.Equal("Barrel", picker.LitName);
            Assert.Equal("Barrel", picker.Rows());
            Assert.True(picker.CloseButton!.HandleActivate());
            Assert.Equal(2, chosen.Count);
            Assert.False(picker.IsOpen);

            // No project: nothing to pick over, no picker opened, the answer let go.
            context.SetProject(null);
            services.Pick(meshes, crate.Id, chosen.Add);
            Assert.Null(opened);
            Assert.Equal(2, chosen.Count);
            picker.Detach();
        }
        finally
        {
            project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    [Fact]
    public void TheSlotDrawsTheAssetsThumbnailInItsGlyphsPlaceOnceThereIsOne()
    {
        Bed bed = new Bed();
        _ = bed.Add("mesh", Wood);
        bed.Show();

        // None generated yet: the type's glyph.
        Assert.Null(bed.Editor("mesh").Slot.Picture);

        bed.WoodPicture = SvgDrawable.FromText(
            "<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8'>"
            + "<rect width='8' height='8'/></svg>");
        bed.Grid.Source = null;
        bed.Show();

        AssetPickerSlot again = bed.Editor("mesh").Slot;
        Assert.Same(bed.WoodPicture, again.Picture);
        Assert.Equal("Wood", again.ShownName);
        again.SetPicture(null);

        // Back to the glyph.
        Assert.Null(again.Picture);
    }

    /// A grid 300 by 240 in a root 400 by 300, over a bag of `objects` objects, its Reference rows
    /// this editor over the bed's own services, and a panel the drags start from.
    private sealed class Bed
    {
        internal Bed(int objects = 1)
        {
            Bag = new PropertyBag(objects);
            Root = GuiFixtures.NewScene(400.0f, 300.0f);
            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);

            Grid = new PropertyGrid();
            Grid.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(300.0f);
                s.Height = LayoutLength.Px(240.0f);
            });

            Root.AddChild(Grid);
            Source = new Panel();
            Root.AddChild(Source);

            Services.AcceptedTypes = (target, outTypes) =>
            {
                if (target == typeof(RefTestMesh))
                {
                    outTypes.Add("ModelAsset");
                    outTypes.Add("MeshAsset");
                }
            };

            Services.Describe = (id, outShown) =>
            {
                if (id != Wood)
                {
                    return false;
                }

                outShown.Name = "Wood";
                outShown.Glyph = "Editor/Icons/Types/MeshAsset.svg";
                outShown.GlyphClass = "cat-rendering";
                outShown.Picture = WoodPicture;
                return true;
            };

            Services.Pick = (types, current, answer) =>
            {
                PickedOver = current;
                PickedFrom.Clear();
                foreach (string type in types)
                {
                    PickedFrom.Add(type);
                }

                Chosen = answer;
            };

            Services.Open = Opened.Add;
            Services.Reveal = Revealed.Add;
            ResourceRefEditor.Register(Grid.Editors, Services);
            Grid.Refresh();
            Bag.SetOnCommit(commit => Commits++);
        }

        internal SceneRoot Root { get; }

        internal PropertyGrid Grid { get; }

        internal PropertyBag Bag { get; }

        internal ResourceRefServices Services { get; } = new ResourceRefServices();

        internal Panel Source { get; }

        internal List<Guid> Opened { get; } = [];

        internal List<Guid> Revealed { get; } = [];

        /// The picker's answer, held until the test gives it.
        internal System.Action<Guid>? Chosen { get; private set; }

        internal List<string> PickedFrom { get; } = [];

        /// What the last pick was opened over.
        internal Guid PickedOver { get; private set; } = Guid.Empty;

        internal int Commits { get; private set; }

        /// Its thumbnail, once "generated".
        internal Drawable? WoodPicture { get; set; }

        internal EventDispatcher D => Root.EventDispatcher;

        internal PropertyInfo Add(string path, Guid value)
        {
            string text = value.Equals(Guid.Empty) ? string.Empty : value.ToString();
            PropertyInfo info = Bag.Add(path, PropertyKind.Reference, new Variant(text));
            info.ReferenceType = typeof(RefTestMesh);
            return info;
        }

        internal void Show()
        {
            Grid.Source = Bag;
            Root.UpdateLayout();
        }

        internal ResourceRefEditor Editor(string path)
        {
            ResourceRefEditor? editor = Grid.FindEditor(path) as ResourceRefEditor;
            Assert.True(editor != null, "a Reference row is this editor");
            return editor;
        }

        /// Whether object `objectIndex`'s value at `path` is `expected`.
        internal bool TextIs(string path, int objectIndex, string expected) =>
            Bag.GetValue(path, objectIndex).AsString == expected;
    }
}
