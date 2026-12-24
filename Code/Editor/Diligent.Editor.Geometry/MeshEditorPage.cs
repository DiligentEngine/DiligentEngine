using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Materials.Resource;
using Diligent.Resource;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Geometry;

/// The mesh viewer, on the preview pages' markup (Data/Editor/PreviewPage.xml): the cooked product
/// on a preview entity, following reloads by product identity, beside the asset's fields and its
/// stats, read only. The material the preview shows it in (kept for this mesh) and, for a LOD chain,
/// the level it draws are the preview's own choices, on its bar, not among the stats. What every
/// asset page does is AssetObjectPage's.
[SuppressMessage("Reliability", "CA1001",
    Justification = "The preview's bar owns the slot and the dropdown it is given, and OnClose "
    + "closes the pane. A page is closed through OnClose, not disposed.")]
public sealed class MeshEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/PreviewPage.xml";

    private readonly PreviewPane? m_pane;

    // The preview's bar holds the controls; these are the page's handles on them.
    private readonly AssetPickerSlot? m_materialSlot;
    private readonly ComboBox? m_lod;

    /// Owned: what draws when no material is picked.
    private readonly Material m_defaultMaterial;

    /// The preview mesh entity, in the preview scene, BY ITS ID: a code reload restores the scene
    /// by rebuilding its entities, which keeps their ids and not their handles.
    private Guid m_entityId;

    /// The picked override, retained; null is the default.
    private Proxy<Material> m_previewMaterial;
    private Guid m_previewMaterialId;

    /// The level the preview draws, -1 the one the game would choose; pushed to ForceLod.
    private int m_previewForceLod = -1;

    /// The cooked product, retained; follows reloads.
    private Proxy<StaticMesh> m_meshProxy;

    /// Product identity, so a hot reload re-points the component.
    private ulong m_lastUid;

    /// It takes `services`; `type` is the mesh asset type it opens (static or skinned).
    public MeshEditorPage(EditorContext context, AssetPageServices services, Instance instance,
        Type type)
        : base(context, services, instance, type, MarkupPath)
    {
        m_defaultMaterial = MaterialPresets.CreatePbr("MeshPreview");
        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "mesh.preview")
            {
                OnFrame = FramePreview,
            };

            PreviewViewport? preview = m_pane.Viewport;
            if (preview != null)
            {
                preview.Camera.Position = new Float3(4.0f, 3.0f, 6.0f);
                preview.Camera.LookAt(new Float3(0.0f, 0.0f, 0.0f));
            }

            // The material the preview shows the mesh in: a slot on the preview's bar.
            m_materialSlot = new AssetPickerSlot
            {
                Tooltip = "The material the preview shows the mesh in (a neutral one when none); "
                    + "kept for this mesh",
            };

            m_materialSlot.AddClass("preview-slot");

            ResourceRefServices? refs = Services.Refs;

            // What makes a Material, asked of the builders.
            m_materialSlot.AcceptTypesOf(refs, typeof(Material));
            if (refs?.Pick != null)
            {
                m_materialSlot.SetOnPick(() => refs.Pick(m_materialSlot!.AcceptedTypes,
                    m_previewMaterialId, picked => SetPreviewMaterial(picked)));
            }

            m_materialSlot.SetOnClear(() => SetPreviewMaterial(Guid.Empty));
            m_materialSlot.SetOnDropped(dropped => SetPreviewMaterial(dropped));
            m_pane.AddControl(m_materialSlot);

            // A chain's level of detail: the one the game would choose, or one held.
            m_lod = new ComboBox
            {
                Tooltip = "The level of detail the preview draws: Auto is the one the game would "
                    + "choose",
                Displayed = false,
            };

            m_lod.AddClass("preview-lod");
            m_lod.SetOnSelectionChanged(index => SetPreviewLod(index - 1));
            m_pane.AddControl(m_lod);
        }

        BuildPreviewScene();

        // Binds the preview material before BindMesh applies it.
        LoadPreviewPref();
        ShowMaterial();
        BindMesh();
    }

    public Guid PreviewMaterial => m_previewMaterialId;

    // === For tests ===

    public PreviewPane? Pane => m_pane;

    public AssetPickerSlot? MaterialSlot => m_materialSlot;

    public ComboBox? LodChoice => m_lod;

    public int PreviewForceLod => m_previewForceLod;

    /// The preview's material, nil for the neutral default; kept with the project per asset.
    public void SetPreviewMaterial(Guid picked)
    {
        m_previewMaterialId = picked;
        m_previewMaterial.Forget();
        if ((Context.Resources != null) && (picked != Guid.Empty))
        {
            m_previewMaterial = Context.Resources.Bind<Material>(picked);
            m_previewMaterial.Retain();
        }
        else
        {
            m_previewMaterial = default;
        }

        ApplyPreviewMaterial();
        SavePreviewPref();
        ShowMaterial();
    }

    /// The level the preview draws (-1: the one the game would choose).
    public void SetPreviewLod(int lod)
    {
        m_previewForceLod = lod;

        MeshComponentManager? meshes = PreviewMeshes();
        EntityHandle entity = PreviewEntity();
        if ((meshes != null) && entity.IsAssigned)
        {
            meshes.Edit(entity).ForceLod = m_previewForceLod;
        }
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_pane?.Update(dt);

        // The product resolving (a cook) or its identity changing (a re-cook): the component
        // pointed at it again, the preview framed, the stats shown again.
        StaticMesh? mesh = m_meshProxy.Get;
        ulong uid = (mesh != null) ? mesh.Uid : 0;
        if (uid != m_lastUid)
        {
            PointComponentAtMesh(mesh);
            m_lastUid = uid;
            FramePreview();
            ShowMesh(mesh);
        }
    }

    // The restore gave the preview entity back without the product, the LOD or the material the
    // page set on it directly: all three set again.
    public override void OnScenesRestored() => PointComponentAtMesh(m_meshProxy.Get);

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        ClearPreviewOverrides();
        m_previewMaterial.Forget();
        m_previewMaterial = default;
        m_meshProxy.Forget();
        m_meshProxy = default;

        // Its preview scene goes before the material it drew with.
        m_pane?.Close();
        base.OnClose();
    }

    private void LoadPreviewPref()
    {
        m_previewMaterialId = MeshPreviewPrefs.Load(Context.ProjectEditorSettings, InstanceId);
        if ((m_previewMaterialId != Guid.Empty) && (Context.Resources != null))
        {
            m_previewMaterial = Context.Resources.Bind<Material>(m_previewMaterialId);
            m_previewMaterial.Retain();
        }
    }

    private void SavePreviewPref()
    {
        if (MeshPreviewPrefs.Save(Context.ProjectEditorSettings, InstanceId, m_previewMaterialId))
        {
            Context.RequestProjectEditorSettingsSave();
        }
    }

    private Scene? PreviewScene => m_pane?.Viewport?.Scene;

    /// The preview world: one entity with a MeshComponent and a sun (the render subsystem gives the
    /// scene its default environment).
    private void BuildPreviewScene()
    {
        Scene? scene = PreviewScene;
        if (scene == null)
        {
            return;
        }

        EntityHandle entity = scene.CreateEntity("PreviewMesh");
        m_entityId = scene.GetEntityId(entity);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            // The mesh lands in BindMesh once the product resolves.
            _ = meshes.Add(entity);
        }

        EntityHandle sun = scene.CreateEntity("Sun");
        Transform t = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
        };

        scene.SetLocalTransform(sun, t);

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            ref LightComponent light = ref lights.Add(sun);
            light.CastsShadows = false;
        }
    }

    /// The cooked product bound by the asset's guid; safe before it is cooked.
    private void BindMesh()
    {
        if (Context.Resources != null)
        {
            m_meshProxy.Forget();
            m_meshProxy = Context.Resources.Bind<StaticMesh>(InstanceId);
            m_meshProxy.Retain();
        }

        StaticMesh? mesh = m_meshProxy.Get;
        PointComponentAtMesh(mesh);
        m_lastUid = (mesh != null) ? mesh.Uid : 0;
        FramePreview();
        ShowMesh(mesh);
    }

    /// The stats as facts, the LOD choice as the chain is, and the preview or why there is none.
    private void ShowMesh(StaticMesh? mesh)
    {
        if (mesh == null)
        {
            SetFact("Status", "Not cooked yet");
            m_pane?.ShowEmpty("Not cooked yet",
                "The preview and the stats show once the mesh has cooked.");
            if (m_lod != null)
            {
                m_lod.Displayed = false;
            }

            return;
        }

        SetFact("Status", "Cooked");
        m_pane?.Show();

        List<string> lines = [];
        MeshStats.Lines(mesh, lines);
        foreach (string line in lines)
        {
            MeshStats.Split(line, out string name, out string value);
            SetFact(name, value);
        }

        if (m_lod != null)
        {
            m_lod.Displayed = mesh.LodCount > 1;

            StringBuilder items = new StringBuilder("Auto");
            for (uint l = 0; l < mesh.LodCount; l++)
            {
                _ = items.Append(string.Create(CultureInfo.InvariantCulture, $"|LOD {l}"));
            }

            m_lod.ItemsText = items.ToString();
            m_lod.SelectedIndex = m_previewForceLod + 1;
        }
    }

    private MeshComponentManager? PreviewMeshes() =>
        PreviewScene?.GetSystem<MeshComponentManager>();

    /// The preview entity's handle now, found by its id; invalid with no preview scene.
    private EntityHandle PreviewEntity() =>
        PreviewScene?.FindEntity(m_entityId) ?? EntityHandle.Invalid;

    /// The preview entity's MeshComponent at `mesh` (null: cleared, not cooked yet).
    private void PointComponentAtMesh(StaticMesh? mesh)
    {
        MeshComponentManager? meshes = PreviewMeshes();
        EntityHandle entity = PreviewEntity();
        if ((meshes == null) || !entity.IsAssigned)
        {
            return;
        }

        ref MeshComponent mc = ref meshes.Edit(entity);
        mc.Mesh.SetId(Guid.Empty);

        // The cooked product, or null while it is not cooked yet.
        mc.Mesh.SetDirect(mesh);

        // The LOD choice drives the real knob.
        mc.ForceLod = m_previewForceLod;
        ApplyPreviewMaterial();
    }

    private void ApplyPreviewMaterial()
    {
        MeshComponentManager? meshes = PreviewMeshes();
        EntityHandle entity = PreviewEntity();
        if ((meshes == null) || !entity.IsAssigned)
        {
            return;
        }

        Material? picked = m_previewMaterial.Get;
        meshes.Edit(entity).SetMaterial(picked ?? m_defaultMaterial);
    }

    /// Detaches the page's material from the preview entity, ahead of letting it go.
    private void ClearPreviewOverrides()
    {
        MeshComponentManager? meshes = PreviewMeshes();
        EntityHandle entity = PreviewEntity();
        if ((meshes == null) || !entity.IsAssigned)
        {
            return;
        }

        ref MeshComponent mc = ref meshes.Edit(entity);
        mc.Mesh.SetId(Guid.Empty);
        mc.Mesh.SetDirect(null);
        mc.Materials?.Clear();
        mc.MaterialCache = null;
    }

    private void ShowMaterial()
    {
        if (m_materialSlot == null)
        {
            return;
        }

        ResourceRefServices? refs = Services.Refs;
        if ((m_previewMaterialId != Guid.Empty) && (refs?.Describe != null))
        {
            ResourceRefShown shown = new ResourceRefShown();
            if (refs.Describe(m_previewMaterialId, shown))
            {
                m_materialSlot.SetValue(shown.Name);
                m_materialSlot.SetGlyph(shown.Glyph, shown.GlyphClass);
                return;
            }
        }

        // The neutral default.
        m_materialSlot.SetValue(string.Empty);
    }

    /// The orbit camera framed on the mesh's bounds.
    private void FramePreview()
    {
        StaticMesh? mesh = m_meshProxy.Get;
        float radius = 1.0f;
        Float3 center = new Float3(0.0f, 0.0f, 0.0f);
        if ((mesh != null) && (mesh.VertexCount > 0))
        {
            center = mesh.Bounds.Center();
            radius = System.Math.Max(0.25f, Length(mesh.Bounds.Extents()));
        }

        m_pane?.Viewport?.Frame(center, radius);
    }
}
