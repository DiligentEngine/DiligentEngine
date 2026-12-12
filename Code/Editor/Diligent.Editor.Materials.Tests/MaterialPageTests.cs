using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Shaders;
using Diligent.Textures.Resource;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Materials.Tests;

/// The material page from the preview pages' markup (Data/Editor/PreviewPage.xml) over a PBR
/// material in a project, with no host (so no preview): its rows laid out from its shader's table
/// (the material's, its properties, its textures, a section per effect group), an edit one undo
/// step, Discard Changes taking them all back, and the preview's shape or mesh kept per material
/// (the bar showing it is no pick).
public class MaterialPageTests
{
    [Fact]
    public void ItsRowsAreItsShadersTableTheMaterialsEachPropertyByItsTypeEachTextureASlot()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Context.Pages.FindFactory(typeof(MaterialAsset)));

        MaterialEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Source);

        // Notices, the material, properties, textures, facts (no field rows).
        Assert.Equal(5, page.Sections.SectionCount);

        PropertyBag material = page.MaterialRows!;
        Assert.NotNull(material.FindInfo("shader"));
        Assert.Equal(PropertyKind.Reference, material.FindInfo("shader")!.Kind);

        // On no shader asset: a built-in, PBR.
        Assert.True(material.FindInfo("builtIn")!.Visible);
        Assert.Equal(0, IntOf(material, "builtIn"));
        Assert.Equal(6, material.FindInfo("blend")!.Choices.Count);

        PropertyBag properties = page.PropertyRows!;
        Assert.NotNull(properties.FindInfo("BaseColor"));
        Assert.Equal(PropertyKind.Color, properties.FindInfo("BaseColor")!.Kind);
        Assert.NotNull(properties.FindInfo("EmissiveColor"));
        Assert.Equal("ColorHdr", properties.FindInfo("EmissiveColor")!.Hint);
        Assert.NotNull(properties.FindInfo("EmissiveColor.intensity"));
        Assert.NotNull(properties.FindInfo("Metallic"));
        Assert.True(properties.FindInfo("Metallic")!.HasRange);
        Assert.True(Near(properties.FindInfo("Metallic")!.Max, 1.0));

        // A slider over its range.
        Assert.Equal("slider", properties.FindInfo("Metallic")!.Hint);

        List<PropertyInfo> textures = [];
        page.TextureRows!.GetProperties(string.Empty, textures);
        Assert.NotEmpty(textures);
        foreach (PropertyInfo texture in textures)
        {
            Assert.Equal(PropertyKind.Reference, texture.Kind);

            // A texture or a render texture.
            Assert.Equal(typeof(Texture), texture.ReferenceType);
        }

        page.OnClose();
    }

    [Fact]
    public void ABuiltInSwitchedLaysTheRowsOutAsItsOwnAndItsUndoAsTheyWere()
    {
        using Bed bed = new Bed();
        MaterialEditorPage page = bed.Open();
        Assert.NotNull(page.PropertyRows!.FindInfo("Metallic"));

        // Unlit.
        page.EditRow(page.MaterialRows!, "builtIn", new Variant(1L));
        page.Refresh();
        Assert.Equal("unlit", page.Source!.ShaderName);

        // PBR's rows gone with it.
        Assert.Null(page.PropertyRows!.FindInfo("Metallic"));
        Assert.NotNull(page.PropertyRows.FindInfo("BaseColor"));

        page.Commands.Undo();
        page.Refresh();
        Assert.NotNull(page.PropertyRows!.FindInfo("Metallic"));
        page.OnClose();
    }

    [Fact]
    public void TheBuiltInRowOffersEachBuiltInPhongLaysTheMaterialOutAsItsOwnOneStep()
    {
        using Bed bed = new Bed();
        MaterialEditorPage page = bed.Open();

        PropertyInfo? builtIn = page.MaterialRows!.FindInfo("builtIn");
        Assert.NotNull(builtIn);
        Assert.Equal(3, builtIn.Choices.Count);
        Assert.Equal("Phong", builtIn.Choices[2].Name);

        page.EditRow(page.MaterialRows!, "builtIn", new Variant(2L));
        page.Refresh();
        Assert.Equal("phong", page.Source!.ShaderName);
        Assert.Equal(2, IntOf(page.MaterialRows!, "builtIn"));
        Assert.NotNull(page.PropertyRows!.FindInfo("Shininess"));
        Assert.Null(page.PropertyRows.FindInfo("Metallic"));

        page.Commands.Undo();
        page.Refresh();
        Assert.Equal("forward", page.Source!.ShaderName);
        Assert.NotNull(page.PropertyRows!.FindInfo("Metallic"));
        page.OnClose();
    }

    [Fact]
    public void AnEditIsOneUndoStepDiscardTakesThemAllBackThePreviewsShapeOrMeshKeptPerMaterial()
    {
        using Bed bed = new Bed();
        MaterialEditorPage page = bed.Open();
        double before = FloatOf(page.PropertyRows!, "Metallic");

        page.EditRow(page.PropertyRows!, "Metallic", new Variant(0.75));
        page.Refresh();
        Assert.True(page.IsDirty);
        Assert.True(Near(FloatOf(page.PropertyRows!, "Metallic"), 0.75));
        page.Commands.Undo();
        page.Refresh();
        Assert.True(Near(FloatOf(page.PropertyRows!, "Metallic"), before));

        // The pipeline state, one step.
        page.EditRow(page.MaterialRows!, "cull", new Variant(0L));
        page.Refresh();
        Assert.Equal(0, IntOf(page.MaterialRows!, "cull"));
        page.Commands.Undo();
        page.Refresh();
        Assert.NotEqual(0, IntOf(page.MaterialRows!, "cull"));

        // A colour's intensity, the part written into its w.
        page.EditRow(page.PropertyRows!, "EmissiveColor.intensity", new Variant(4.0));
        page.Refresh();
        Assert.True(Near(MaterialSourceEdit.ReadFloat4(page.Source!, "EmissiveColor").W, 4.0));
        page.Commands.Undo();

        // Discard Changes takes every unsaved edit back.
        page.EditRow(page.PropertyRows!, "Metallic", new Variant(0.25));
        page.EditRow(page.MaterialRows!, "cull", new Variant(0L));
        _ = page.DiscardChanges();
        page.Refresh();
        Assert.False(page.IsDirty);
        Assert.False(page.Commands.CanUndo);
        Assert.True(Near(FloatOf(page.PropertyRows!, "Metallic"), before));
        Assert.NotEqual(0, IntOf(page.MaterialRows!, "cull"));

        // The plane.
        page.SetPreviewShape(2);
        page.OnClose();

        MaterialEditorPage again = bed.Open();
        Assert.Equal(2u, again.PreviewShape);

        // A mesh picked is kept too: the page showing the kept choice on its bar (the shape box set
        // from code) is no shape picked, which would put the mesh away.
        Guid mesh = new Guid(0x1234, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x56);
        again.SetPreviewMesh(mesh);
        again.OnClose();

        MaterialEditorPage third = bed.Open();
        Assert.Equal(mesh, third.PreviewMesh);

        // The bar shown again.
        third.Refresh();
        third.OnClose();

        MaterialEditorPage fourth = bed.Open();
        Assert.Equal(mesh, fourth.PreviewMesh);

        // The user's pick of a shape is one, and puts the mesh away.
        Assert.NotNull(fourth.ShapeChoice);

        // The cylinder.
        fourth.ShapeChoice.SelectByUser(3);
        Assert.Equal(3u, fourth.PreviewShape);
        Assert.Equal(Guid.Empty, fourth.PreviewMesh);
        fourth.OnClose();
    }

    /// A gesture's previews reach the source as they go (the preview built from it), one undo step
    /// at its commit, from the source before it; a cancel takes them back.
    [Fact]
    public void AGesturesPreviewsReachTheSourceAsTheyGoOneStepAtItsCommitACancelTakesThemBack()
    {
        using Bed bed = new Bed();
        MaterialEditorPage page = bed.Open();
        PropertyBag properties = page.PropertyRows!;
        float before = MaterialSourceEdit.ReadFloat(page.Source!, "Roughness");

        // As a slider's drag: begun, previewed twice, committed.
        properties.BeginEdit("Roughness");
        properties.PreviewEdit("Roughness", new PropertyWrite(new Variant(0.3)));

        // Live: the preview built from it.
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), 0.3));
        properties.PreviewEdit("Roughness", new PropertyWrite(new Variant(0.4)));
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), 0.4));

        // No step while it goes.
        Assert.False(page.Commands.CanUndo);
        properties.CommitEdit("Roughness", new PropertyWrite(new Variant(0.4)));
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), 0.4));

        // The gesture's one step, back to before it.
        page.Commands.Undo();
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), before));
        Assert.False(page.Commands.CanUndo);

        // Given up with Escape: the source as it was.
        properties.BeginEdit("Roughness");
        properties.PreviewEdit("Roughness", new PropertyWrite(new Variant(0.9)));
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), 0.9));
        properties.CancelEdit("Roughness");
        Assert.True(Near(MaterialSourceEdit.ReadFloat(page.Source!, "Roughness"), before));
        Assert.False(page.Commands.CanUndo);
        page.OnClose();
    }

    [Fact]
    public void AShaderThatHasNotCookedIsRefusedSayingSoTheMaterialKeepsItsOwn()
    {
        using Bed bed = new Bed();

        // A shader asset with no cooked product yet (never saved, or broken).
        Instance? shader = bed.Project.SourceDb.RootGroup.CreateInstance("Glow",
            typeof(MaterialAsset).FullName!);
        Assert.NotNull(shader);

        List<string> notices = [];
        bed.Context.OnNotice = (kind, message) => notices.Add(message);

        MaterialEditorPage page = bed.Open();
        page.EditRow(page.MaterialRows!, "shader", new Variant(shader.Id.ToString()));

        // Refused: still the built-in PBR.
        Assert.Equal(Guid.Empty, page.Source!.ShaderId);
        Assert.False(page.Commands.CanUndo);
        Assert.Contains("has not cooked", Assert.Single(notices),
            StringComparison.OrdinalIgnoreCase);
        page.OnClose();
    }

    /// A material's effect groups: a section each, titled by the effect, its rows from the group's
    /// parameters, its values the group's. Without a host the page has no shader system, so the
    /// rows are the group's own layout (no ranges) and no group is added for a material that lacks
    /// one.
    [Fact]
    public void AMaterialCarryingTheWindGroupHasAWindSectionOneWithoutHasNone()
    {
        using Bed bed = new Bed();
        MaterialEditorPage bare = bed.Open();
        Assert.NotNull(bare.Source);
        Assert.Empty(bare.Source.Effects);
        Assert.Null(bare.EffectRows("Wind"));

        // Notices, the material, properties, textures, facts.
        Assert.Equal(5, bare.Sections.SectionCount);
        bare.OnClose();

        GiveWoodWind(bed);
        MaterialEditorPage page = bed.Open();

        // And Wind.
        Assert.Equal(6, page.Sections.SectionCount);

        PropertyBag? wind = page.EffectRows("Wind");
        Assert.NotNull(wind);

        PropertyInfo? strength = wind.FindInfo("Strength");
        Assert.NotNull(strength);
        Assert.Equal(PropertyKind.Float, strength.Kind);
        Assert.Equal("Strength", strength.DisplayName);
        Assert.NotNull(wind.FindInfo("Speed"));
        Assert.NotNull(wind.FindInfo("Height"));
        Assert.True(Near(FloatOf(wind, "Strength"), 0.25));
        Assert.True(Near(FloatOf(wind, "Speed"), 1.0));

        // The shader's own rows keep no wind of theirs.
        Assert.Null(page.PropertyRows!.FindInfo("WindStrength"));
        page.OnClose();
    }

    [Fact]
    public void AnEditOfWindStrengthLandsInTheSourcesWindGroupOneUndoStep()
    {
        using Bed bed = new Bed();
        GiveWoodWind(bed);

        MaterialEditorPage page = bed.Open();
        PropertyBag? wind = page.EffectRows("Wind");
        Assert.NotNull(wind);

        page.EditRow(wind, "Strength", new Variant(0.8));
        page.Refresh();
        Assert.True(page.IsDirty);
        Assert.True(Near(SourceEffectFloat(page.Source!, "Wind", "Strength"), 0.8));

        // Its neighbours untouched.
        Assert.True(Near(SourceEffectFloat(page.Source!, "Wind", "Speed"), 1.0));
        Assert.NotNull(page.EffectRows("Wind"));
        Assert.True(Near(FloatOf(page.EffectRows("Wind")!, "Strength"), 0.8));

        page.Commands.Undo();
        page.Refresh();
        Assert.True(Near(SourceEffectFloat(page.Source!, "Wind", "Strength"), 0.25));
        Assert.NotNull(page.EffectRows("Wind"));
        Assert.True(Near(FloatOf(page.EffectRows("Wind")!, "Strength"), 0.25));
        page.OnClose();
    }

    /// The section follows the group across a shader switch: a built-in that declares WIND (all
    /// three do) keeps the group, values and all, and the rows laid out again for the new shader
    /// keep its section; the undo too.
    [Fact]
    public void ABuiltInSwitchedKeepsTheWindGroupAndItsSectionAndItsUndoToo()
    {
        using Bed bed = new Bed();
        GiveWoodWind(bed);

        MaterialEditorPage page = bed.Open();
        Assert.NotNull(page.EffectRows("Wind"));

        // Unlit declares WIND as PBR does: the group, and its section, stay.
        page.EditRow(page.MaterialRows!, "builtIn", new Variant(1L));
        page.Refresh();
        Assert.Equal("unlit", page.Source!.ShaderName);
        Assert.NotNull(page.EffectRows("Wind"));
        Assert.True(Near(FloatOf(page.EffectRows("Wind")!, "Strength"), 0.25));

        page.Commands.Undo();
        page.Refresh();
        Assert.Equal("forward", page.Source!.ShaderName);
        Assert.NotNull(page.EffectRows("Wind"));
        page.OnClose();
    }

    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-5;

    private static double FloatOf(PropertyBag rows, string path) =>
        rows.GetValue(path, 0).AsFloat;

    private static long IntOf(PropertyBag rows, string path) => rows.GetValue(path, 0).AsInt;

    /// The Wind effect's table, parsed as the cook parses wind.hlsli.
    private static ShaderEffect WindTable()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n{\n    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n    float Height = 1 [0.01, 100];\n}\n", 0, block);
        Assert.True(block.IsOk);

        ShaderEffect effect = new ShaderEffect();
        block.Effect.CopyTo(effect);
        return effect;
    }

    /// A float of an effect group in the material's source; -1 when it has none such.
    private static float SourceEffectFloat(MaterialSource source, string effect, string name)
    {
        foreach (MaterialEffectGroupSource group in source.Effects)
        {
            if (group.Name != effect)
            {
                continue;
            }

            for (int i = 0; (i < group.PropertyNames.Count)
                && (i < group.PropertyOffsets.Count); i++)
            {
                if ((group.PropertyNames[i] == name)
                    && (((int)group.PropertyOffsets[i] + sizeof(float)) <= group.Values.Count))
                {
                    return MemoryMarshal.Read<float>(
                        CollectionsMarshal.AsSpan(group.Values)[(int)group.PropertyOffsets[i]..]);
                }
            }
        }

        return -1.0f;
    }

    /// The bed's Wood as a PBR material carrying the Wind group, at a strength of 0.25.
    private static void GiveWoodWind(Bed bed)
    {
        ShaderEffect wind = WindTable();
        Material card = MaterialPresets.CreatePbr("Wood");
        card.AddEffectGroup(wind);
        card.SetDefaultFloat("Wind.Strength", 0.25f);

        MaterialAsset asset = new MaterialAsset();
        MaterialSource.FromMaterial(card, Guid.Empty, asset.Source);
        Assert.Single(asset.Source.Effects);
        Assert.True(bed.Wood.WriteObject(asset).IsOk);
    }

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

    /// A project holding a PBR material ("Wood") and its editor settings.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_material_page_project";

        internal Bed()
        {
            // The asset's types and the preferences' section.
            MaterialEditor.Register(Context, Services);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;

            Wood = Project.SourceDb.RootGroup.CreateInstance("Wood",
                typeof(MaterialAsset).FullName!)!;
            Assert.NotNull(Wood);

            MaterialAsset asset = new MaterialAsset();
            MaterialShaderLayout.SetBuiltInShader(asset.Source, BuiltinShading.Pbr);
            Assert.True(Wood.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal SettingsStore Store { get; } = new SettingsStore();

        /// What the registered factories make pages with: the markup.
        internal AssetPageServicesSource Services { get; } =
            new AssetPageServicesSource(() => new AssetPageServices { LoadMarkup = LoadMarkup });

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Wood { get; }

        /// The page over the material.
        internal MaterialEditorPage Open() =>
            new MaterialEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, Wood);

        public void Dispose()
        {
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
