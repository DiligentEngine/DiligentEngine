using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using Label = Diligent.GUI.Label;

namespace Diligent.Editor.Generic.Tests;

/// The generic page from its markup (Data/Editor/AssetForm.xml) over the probe asset in a project:
/// its rows by their keys (an array's folded under its key, a blob read only, a guid a reference),
/// an edit and its undo, a change of shape, Save, and an asset that does not read.
public class GenericPageTests
{
    [Fact]
    public void TheFieldsAsRowsByTheirKeysAnArraysFoldedABlobReadOnlyAGuidAReference()
    {
        using Bed bed = new Bed();
        GenericAssetEditorPage page = bed.Open(bed.Probe);
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Content);

        // The kit's bar: save, undo, redo, discard, cook, rebuild.
        Assert.NotNull(page.Bar);
        Assert.Equal(6, page.Bar.Count);
        Assert.NotNull(page.Grid);
        Assert.NotNull(page.Bag);
        Assert.Same(page.Bag, page.Grid.Source);

        Label? kind = page.Content.FindElement("form-kind") as Label;
        Assert.NotNull(kind);
        Assert.Equal("Form Probe", kind.Text);
        Assert.False(page.Content.FindElement("form-state")!.Displayed);

        PropertyBag bag = page.Bag;
        string friction = PathOf(page, "friction");
        Assert.NotEqual(string.Empty, friction);
        Assert.Equal(PropertyKind.Float, bag.FindInfo(friction)!.Kind);
        Assert.Equal("Friction", bag.FindInfo(friction)!.ShownName);
        Assert.Equal("friction", bag.FindInfo(friction)!.Description);

        string group = PathOf(page, "group");
        Assert.Equal(PropertyKind.Integer, bag.FindInfo(group)!.Kind);
        Assert.True(bag.FindInfo(group)!.HasRange);
        Assert.Equal(PropertyKind.Bool, bag.FindInfo(PathOf(page, "enabled"))!.Kind);
        Assert.Equal(PropertyKind.String, bag.FindInfo(PathOf(page, "note"))!.Kind);

        // The guid: one reference row, its id as text.
        string mesh = PathOf(page, "mesh");
        Assert.Equal(PropertyKind.Reference, bag.FindInfo(mesh)!.Kind);
        Assert.NotEqual(string.Empty, bag.GetValue(mesh, 0).AsString);

        // The blob: its size, read only.
        string blob = PathOf(page, "blob");
        Assert.True(bag.FindInfo(blob)!.ReadOnly);
        Assert.Equal("4 bytes", bag.GetValue(blob, 0).AsString);

        // The array: its elements under one group named by its key, folded; its count no row, nor
        // the version envelope's entries.
        string first = PathOf(page, "weights[0]");
        string second = PathOf(page, "weights[1]");
        string parent = new string(Toolkit.ParentPropertyPath(first));
        Assert.NotEqual(string.Empty, parent);
        Assert.Equal(parent, new string(Toolkit.ParentPropertyPath(second)));
        Assert.Equal(PropertyKind.Group, bag.FindInfo(parent)!.Kind);
        Assert.Equal("Weights", bag.FindInfo(parent)!.ShownName);
        Assert.False(page.Grid.IsOpen(parent));
        Assert.Equal(string.Empty, page.PathOf(FieldIndex(page, "weights")));
        Assert.Equal(string.Empty, page.PathOf(FieldIndex(page, "version")));
        page.OnClose();
    }

    [Fact]
    public void AnEditIsOneUndoStepAFlippedBranchBuildsTheRowsAgainAndSaveWritesTheAsset()
    {
        using Bed bed = new Bed();
        GenericAssetEditorPage page = bed.Open(bed.Probe);

        string friction = PathOf(page, "friction");
        page.Edit(friction, new Variant(0.25));
        Assert.True(page.IsDirty);
        Assert.True(Near(page.Fields[FieldIndex(page, "friction")].FloatValue, 0.25));

        page.Commands.Undo();
        page.Refresh();
        Assert.True(Near(page.Fields[FieldIndex(page, "friction")].FloatValue, 0.5));
        Assert.True(Near(page.Bag!.GetValue(friction, 0).AsFloat, 0.5));

        page.Commands.Redo();
        page.Refresh();
        Assert.True(Near(page.Bag!.GetValue(friction, 0).AsFloat, 0.25));

        // A guid that is not one leaves the field as it was.
        string mesh = PathOf(page, "mesh");
        string before = page.Bag!.GetValue(mesh, 0).AsString;
        page.Edit(mesh, new Variant("not a guid"));
        page.Refresh();
        Assert.Equal(before, page.Bag!.GetValue(mesh, 0).AsString);

        // hasExtra on: Serialize writes `extra` now, so the rows are built again with it.
        Assert.Equal(string.Empty, page.PathOf(FieldIndex(page, "extra")));
        page.Edit(PathOf(page, "hasExtra"), new Variant(true));
        page.Refresh();
        Assert.NotEqual(string.Empty, PathOf(page, "extra"));
        Assert.Same(page.Bag, page.Grid!.Source);

        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty);

        FormProbeAsset? probe = bed.Probe.ReadObject() as FormProbeAsset;
        Assert.NotNull(probe);
        Assert.True(Near(probe.Friction, 0.25));
        Assert.True(probe.HasExtra);
        page.OnClose();
    }

    [Fact]
    public void AnAssetThatDoesNotReadSaysSoInPlaceOfTheRows()
    {
        using Bed bed = new Bed();
        GenericAssetEditorPage page = bed.Open(bed.Unread);
        Assert.True(page.LoadFailed);
        Assert.NotNull(page.Content);
        Assert.True(page.Content.FindElement("form-state")!.Displayed);
        Assert.False(page.Grid!.Displayed);
        Assert.Empty(page.Fields);
        Assert.True(page.Save().IsError);
        page.OnClose();
    }

    /// The page had no outside refresh: it went on showing (and would save over) the old values.
    [Fact]
    public void AnAssetWrittenOutsideThePageShowsWhenCleanAndKeepsTheEditsWhenNot()
    {
        using Bed bed = new Bed();
        GenericAssetEditorPage page = bed.Open(bed.Probe);
        int index = FieldIndex(page, "friction");

        FormProbeAsset outside = new FormProbeAsset
        {
            Friction = 0.9f,
        };

        Assert.True(bed.Probe.WriteObject(outside).IsOk);
        page.OnAssetExternallyModified();
        page.Refresh();
        Assert.True(Near(page.Fields[index].FloatValue, 0.9));
        Assert.False(page.IsDirty);
        Assert.False(page.Commands.CanUndo);

        // With an edit: kept, the outside write not taken.
        page.Edit(PathOf(page, "friction"), new Variant(0.25));
        outside.Friction = 0.1f;
        Assert.True(bed.Probe.WriteObject(outside).IsOk);
        page.OnAssetExternallyModified();
        page.Refresh();
        Assert.True(Near(page.Fields[index].FloatValue, 0.25));
        Assert.True(page.IsDirty);
    }

    private static int FieldIndex(GenericAssetEditorPage page, string label)
    {
        int index = AssetForm.IndexOf([.. page.Fields], label);
        return (index >= 0) ? index : page.Fields.Count;
    }

    private static string PathOf(GenericAssetEditorPage page, string label) =>
        page.PathOf(FieldIndex(page, label));

    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-5;

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A project holding the probe ("Probe", two weights) and an asset with nothing written
    /// ("Unread"), the page over either from its markup.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_generic_page_project";

        internal Bed()
        {
            // The probe read back by its type, as an asset type registers itself.
            string typeName = typeof(FormProbeAsset).FullName!;
            GlobalSerializableRegistry.Current.Register(TypeId.Of(typeName),
                () => new FormProbeAsset());

            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Group top = Project.SourceDb.RootGroup;
            Probe = top.CreateInstance("Probe", typeName)!;
            Unread = top.CreateInstance("Unread", typeName)!;
            Assert.NotNull(Probe);
            Assert.NotNull(Unread);

            FormProbeAsset asset = new FormProbeAsset();
            asset.Weights.Add(1.0f);
            asset.Weights.Add(2.0f);
            Assert.True(Probe.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Probe { get; }

        internal Instance Unread { get; }

        /// The page over `instance`.
        internal GenericAssetEditorPage Open(Instance instance) =>
            new GenericAssetEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
