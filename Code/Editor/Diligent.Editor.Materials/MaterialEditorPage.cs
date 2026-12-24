using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.Textures.Resource;

namespace Diligent.Editor.Materials;

/// The material page, on the preview pages' markup (Data/Editor/PreviewPage.xml): the material on a
/// preview shape lit by a sun and the default sky (its clock running, so a shader that moves with
/// Time moves), beside its rows. The authored form IS the runtime source (MaterialSource), so Save
/// writes it back and asks for a cook; every live proxy bound to the cooked product then hot-swaps.
///
/// The rows are the material's, not its fields' (a source in parallel arrays: names, offsets, a
/// uniform blob): under Material its shader (a shader asset, or a built-in, PBR, Unlit or Phong)
/// and its pipeline state (blend, depth, cull); under Properties each value its shader declares, by
/// its type; under Textures each texture slot; then a section per effect group the material carries
/// (Wind: its Strength, Speed and Height), its values the group's (`Wind.Strength`). A shader
/// switched, undone or recooked lays the rows out again. What the preview shows the material on (a
/// shape, or a mesh of the project) is on the preview's bar, and kept per material with the project.
///
/// Edits are whole-source snapshot commands (EditMaterialCommand): the serialized MaterialSource
/// before and after (it is tiny), exact undo whatever the layout, consecutive edits of one row
/// merged. Every apply rebuilds the preview's material, so a scrub reads live on the shape.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The preview bar's nodes belong to the content's tree, which owns every node "
        + "the markup and the page added to it.")]
public sealed partial class MaterialEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/PreviewPage.xml";

    /// A section per effect group, in the source's order, and the group each shows.
    private readonly List<PropertyBag> m_effectRows = [];
    private readonly List<string> m_effectRowNames = [];

    /// The source as it was before a gesture's previews.
    private readonly List<byte> m_gestureBefore = [];

    /// Retained proxies of the textures the preview material captured, and the views it captured
    /// them at; a view change (a late cook, a reload) rebuilds the material.
    private readonly List<Proxy<Texture>> m_previewTextures = [];
    private readonly List<TextureViewHandle> m_previewTextureViews = [];

    /// What the shader asset declares, for the rows' ranges.
    private readonly List<ShaderProperty> m_shaderTable = [];

    private readonly PreviewPane? m_pane;

    /// The markup's bar owns them, as it owns every node added to the tree.
    private ComboBox? m_shapeChoice;
    private AssetPickerSlot? m_meshSlot;

    /// The rows' sections: the material's (shader, pipeline state), its properties, its textures.
    /// Made again with the layout; the base's sections let go of them first (ClearSections).
    private PropertyBag? m_materialRows;
    private PropertyBag? m_propertyRows;
    private PropertyBag? m_textureRows;

    /// The layout changed: the rows made again on the next Refresh, never inside the grid's commit
    /// that caused it.
    private bool m_rowsDirty;

    /// The values changed under the rows: shown again on the next Refresh.
    private bool m_reshow;

    /// A gesture under way (a drag, a scrub, a picker open): its previews are written to the source
    /// as they go, so the preview shows them, with no undo step.
    private bool m_previewing;
    private bool m_inGesture;

    /// The preview shape entity, in the preview scene, BY ITS ID: a code reload restores the
    /// scene by rebuilding its entities, which keeps their ids and not their handles.
    private Guid m_shapeId;

    /// Its handle now, found by its id; invalid while there is none.
    private EntityHandle PreviewShapeEntity =>
        PreviewScene?.FindEntity(m_shapeId) ?? EntityHandle.Invalid;

    /// Owned: runtime built, never an asset. Null while a mesh of the project is the preview's.
    private StaticMesh? m_previewMesh;

    /// The preview entity draws it directly.
    private Material? m_previewMaterial;

    /// Index into MaterialPreviewShapes.
    private uint m_previewShape;

    /// Nil: the shape.
    private Guid m_previewMeshGuid = Guid.Empty;

    /// The material's shader asset, when it is on one: its resource (the version says when it
    /// recooked) and its property table (the rows' ranges).
    private Proxy<ShaderResource> m_shader;
    private ulong m_shaderVersion;

    /// What the shader asset's vertex stage declares: the effects its materials carry.
    private ShaderFlags m_shaderVertexVariants = ShaderFlags.None;

    /// The renderer's shader system (borrowed; null without a host): the effects' tables.
    private readonly ShaderSystem? m_effectSystem;

    /// It takes `services`.
    public MaterialEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(MaterialAsset), MarkupPath)
    {
        // Its source holds arrays no one edits by hand: the rows are the material's own.
        HideAssetRows();
        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "material.preview");
            m_pane.OnFrame = FramePreview;
            if (m_pane.Viewport != null)
            {
                // The scene's clock runs only while it simulates: a material on a shader that
                // animates with Time() (a scrolling surface, moving vertices, wind) moves.
                m_pane.Viewport.Scene?.SetSimulationEnabled(true);
                m_pane.Viewport.Camera.Position = new Float3(0.0f, 0.9f, 2.6f);
                m_pane.Viewport.Camera.LookAt(new Float3(0.0f, 0.0f, 0.0f));
            }

            AddPreviewControls();
        }

        MaterialAsset? edited = Edited;
        if ((edited != null) && (edited.Source.ShaderId == Guid.Empty)
            && !ForwardMaterialContract.IsComplete(edited.Source, out string lackingName))
        {
            const string Stale = "(a stale source); make it again, the runtime refuses to "
                + "build it";
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: material '{Title}' is missing the forward shader property "
                + $"'{lackingName}' {Stale}");
        }

        RenderSubsystem? render = Services.Host?.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render != null)
        {
            m_effectSystem = render.Shaders;
        }

        // A material on a shader asset shows the shader's current properties.
        BindShader();
        BuildPreviewScene();

        // The shape or mesh this material was last shown on.
        LoadPreviewPref();
        if ((m_previewShape != 0) || (m_previewMeshGuid != Guid.Empty))
        {
            ApplyPreviewMesh();
        }

        BuildRows();
        ShowNotices();
        RebuildPreviewMaterial();
        if ((m_pane != null) && (Edited != null))
        {
            m_pane.Show();
        }
    }

    // === For tests ===

    /// The material's source; null when it did not read.
    public MaterialSource? Source => Edited?.Source;

    public PreviewPane? Pane => m_pane;

    public ComboBox? ShapeChoice => m_shapeChoice;

    public PropertyBag? MaterialRows => m_materialRows;

    public PropertyBag? PropertyRows => m_propertyRows;

    public PropertyBag? TextureRows => m_textureRows;

    public uint PreviewShape => m_previewShape;

    public Guid PreviewMesh => m_previewMeshGuid;

    private MaterialAsset? Edited => ObjectAs<MaterialAsset>();

    /// The preview's shape (an index into MaterialPreviewShapes), kept per material; a shape picked
    /// takes over from a mesh.
    public void SetPreviewShape(uint shape)
    {
        m_previewShape = (shape < (uint)MaterialPreviewShapes.Names.Length) ? shape : 0;
        m_previewMeshGuid = Guid.Empty;
        ApplyPreviewMesh();
        SavePreviewPref();
        m_reshow = true;
    }

    /// A mesh of the project to show the material on (nil: the shape), kept per material.
    public void SetPreviewMesh(Guid mesh)
    {
        m_previewMeshGuid = mesh;
        ApplyPreviewMesh();
        SavePreviewPref();
        m_reshow = true;
    }

    /// An effect group's section (`Wind`), or null when the material carries no such group.
    public PropertyBag? EffectRows(string effect)
    {
        for (int g = 0; g < m_effectRowNames.Count; g++)
        {
            if (m_effectRowNames[g] == effect)
            {
                return m_effectRows[g];
            }
        }

        return null;
    }

    /// Writes `value` to row `path` of `rows` as the grid commits an edit (one undo step).
    public void EditRow(PropertyBag rows, string path, Variant value)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // As the grid's commit leaves it.
        rows.SetValue(path, 0, value);
        Committed(rows, path, value);
    }

    /// Restores a source snapshot, the undo and redo path, and rebuilds the preview.
    public void ApplySourceBlob(ReadOnlySpan<byte> blob)
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        Guid shaderBefore = asset.Source.ShaderId;
        List<string> layoutBefore = [];
        RowLayoutOf(asset.Source, layoutBefore);
        MaterialSourceEdit.Apply(asset.Source, blob);

        // A shader switched (or its switch undone) changes the rows and what the preview binds.
        if (asset.Source.ShaderId != shaderBefore)
        {
            BindShader();
        }

        m_rowsDirty |= !SameLayout(layoutBefore, asset.Source);
        m_reshow = true;
        ShowNotices();
        RebuildPreviewMaterial();
    }

    public void SnapshotSource(List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        MaterialAsset? asset = Edited;
        if (asset != null)
        {
            MaterialSourceEdit.Snapshot(asset.Source, outBlob);
        }
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_pane?.Update(dt);

        // A bound texture's live view no longer the one the material captured (a cook, a reload):
        // the preview's material made again.
        for (int i = 0; i < m_previewTextures.Count; i++)
        {
            Texture? texture = m_previewTextures[i].Get;
            TextureViewHandle live = (texture != null) ? texture.View : TextureViewHandle.Invalid;
            if (live != m_previewTextureViews[i])
            {
                RebuildPreviewMaterial();
                break;
            }
        }

        // The shader asset recooked (its properties may have changed): re-lay the material by it.
        ShaderResource? shader = m_shader.Get;
        if ((shader != null) && (shader.Version != m_shaderVersion))
        {
            BindShader();
            ShowNotices();
            RebuildPreviewMaterial();
        }
    }

    /// The rows shown again from the source (after an undo), or laid out again (a shader switched).
    public override void Refresh()
    {
        base.Refresh();
        if (m_rowsDirty)
        {
            BuildRows();
        }
        else if (m_reshow)
        {
            ShowValues();
        }

        m_rowsDirty = false;
        m_reshow = false;
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        m_pane?.Close();

        // The Beef's destructor did this: the grid lets go of the rows, the preview entity lets go
        // of the page's mesh and material, and the page lets go of what it retained.
        ClearSections();
        DeleteRows();
        ClearPreviewOverrides();
        ForgetPreviewTextures();
        m_shader.Forget();
        m_previewMaterial = null;
        m_previewMesh = null;
        base.OnClose();
    }

    /// What the rows are laid out from: the shader's property names, then each effect group's
    /// `Effect.Property` names. A change of it (a shader switched, its undo) lays them out again.
    private static void RowLayoutOf(MaterialSource source, List<string> outNames)
    {
        foreach (string name in source.PropertyNames)
        {
            outNames.Add(name);
        }

        foreach (MaterialEffectGroupSource group in source.Effects)
        {
            foreach (string name in group.PropertyNames)
            {
                outNames.Add(string.Create(CultureInfo.InvariantCulture, $"{group.Name}.{name}"));
            }
        }
    }

    private static bool SameLayout(List<string> before, MaterialSource source)
    {
        List<string> now = [];
        RowLayoutOf(source, now);
        if (now.Count != before.Count)
        {
            return false;
        }

        for (int i = 0; i < now.Count; i++)
        {
            if (now[i] != before[i])
            {
                return false;
            }
        }

        return true;
    }

    /// Runs `mutate` on the source and records the before and after as one command merged per
    /// `mergeKey` (the mutation already ran; its Execute puts back what is there).
    private void ApplyEdit(string mergeKey, Action<MaterialSource> mutate)
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        if (m_previewing)
        {
            // A preview: written to the source and shown, the source before the gesture kept.
            if (!m_inGesture)
            {
                SnapshotSource(m_gestureBefore);
                m_inGesture = true;
            }

            mutate(asset.Source);
            RebuildPreviewMaterial();
            return;
        }

        // The gesture's one step starts from the source before its previews.
        List<byte> before = [];
        if (m_inGesture)
        {
            before.AddRange(m_gestureBefore);
        }
        else
        {
            SnapshotSource(before);
        }

        m_inGesture = false;
        m_gestureBefore.Clear();

        // The rows follow a change of what the material holds (a built-in switched): the command's
        // Execute applies `after` over itself, so it cannot see that change.
        List<string> layoutBefore = [];
        RowLayoutOf(asset.Source, layoutBefore);
        mutate(asset.Source);
        m_rowsDirty |= !SameLayout(layoutBefore, asset.Source);

        List<byte> after = [];
        SnapshotSource(after);
        _ = Commands.Execute(new EditMaterialCommand(this, mergeKey, [.. before], [.. after]));
    }

    /// A gesture given up: the source as it was before its previews, the preview with it.
    private void CancelGesture()
    {
        if (!m_inGesture)
        {
            return;
        }

        m_inGesture = false;
        ApplySourceBlob([.. m_gestureBefore]);
        m_gestureBefore.Clear();
    }

    /// The stale source and the shader that has not cooked, each a notice while it holds.
    private void ShowNotices()
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        string missing = string.Empty;
        bool complete = (asset.Source.ShaderId != Guid.Empty)
            || ForwardMaterialContract.IsComplete(asset.Source, out missing);
        const string Older = "it was made by an older editor. Make it again; the game refuses to "
            + "build it.";
        SetNotice("stale", complete
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture,
                $"This material lacks the forward shader's {missing}: {Older}"));
        SetNotice("shader", ((asset.Source.ShaderId != Guid.Empty) && (m_shaderTable.Count == 0))
            ? "Its shader has not cooked (or has errors): its rows are its own until it does."
            : string.Empty);
    }
}
