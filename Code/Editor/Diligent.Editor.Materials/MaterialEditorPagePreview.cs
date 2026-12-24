using System;
using System.Text;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Materials.Resource;
using Diligent.Resource;
using Diligent.Shaders.Resource;
using Diligent.RHI;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using MaterialAsset = Diligent.Materials.Pipeline.MaterialAsset;
using static Diligent.Core.Math;

namespace Diligent.Editor.Materials;

/// The preview half: the scene, the material rebuilt from the source, the shape or mesh the
/// material draws on (chosen on the preview's bar), and the per material preview preference.
public sealed partial class MaterialEditorPage
{
    private Scene? PreviewScene => m_pane?.Viewport?.Scene;

    /// The preview's bar: the shape the material is shown on, or a mesh of the project.
    private void AddPreviewControls()
    {
        if (m_pane == null)
        {
            return;
        }

        m_shapeChoice = new ComboBox();
        m_shapeChoice.AddClass("preview-shape");
        m_shapeChoice.Tooltip = "The shape the preview shows the material on";

        StringBuilder items = new StringBuilder();
        foreach (string shape in MaterialPreviewShapes.Names)
        {
            if (items.Length != 0)
            {
                _ = items.Append('|');
            }

            _ = items.Append(shape);
        }

        m_shapeChoice.ItemsText = items.ToString();

        // The user's pick only (its change event): a selection set from code (the page showing the
        // kept shape) must not count as a shape picked, which would put the kept mesh away.
        m_shapeChoice.AddEventListener(EventType.Changed,
            e => SetPreviewShape((uint)System.Math.Max(0, m_shapeChoice!.SelectedIndex)));
        m_pane.AddControl(m_shapeChoice);

        // Or a mesh from the project, its real UVs (an imported model), in place of the shape.
        m_meshSlot = new AssetPickerSlot();
        m_meshSlot.AddClass("preview-slot");
        m_meshSlot.Tooltip = "A mesh from the project to show the material on, in place of the "
            + "shape";

        ResourceRefServices? refs = Services.Refs;

        // What makes a StaticMesh, asked of the builders.
        m_meshSlot.AcceptTypesOf(refs, typeof(StaticMesh));
        if (refs?.Pick != null)
        {
            m_meshSlot.SetOnPick(() => refs.Pick(m_meshSlot!.AcceptedTypes, m_previewMeshGuid,
                picked => SetPreviewMesh(picked)));
        }

        m_meshSlot.SetOnClear(() => SetPreviewMesh(Guid.Empty));
        m_meshSlot.SetOnDropped(dropped => SetPreviewMesh(dropped));
        m_pane.AddControl(m_meshSlot);
    }

    /// The preview bar's choices as they are now.
    private void ShowPreviewChoices()
    {
        if ((m_shapeChoice != null) && (m_shapeChoice.SelectedIndex != (int)m_previewShape))
        {
            m_shapeChoice.SelectedIndex = (int)m_previewShape;
        }

        if (m_meshSlot == null)
        {
            return;
        }

        ResourceRefServices? refs = Services.Refs;
        if ((m_previewMeshGuid != Guid.Empty) && (refs?.Describe != null))
        {
            ResourceRefShown shown = new ResourceRefShown();
            if (refs.Describe(m_previewMeshGuid, shown))
            {
                m_meshSlot.SetValue(shown.Name);
                m_meshSlot.SetGlyph(shown.Glyph, shown.GlyphClass);
                return;
            }
        }

        // The shape.
        m_meshSlot.SetValue(string.Empty);
    }

    /// The preview world: the material's shape and a sun (the render subsystem gives the scene its
    /// default environment).
    private void BuildPreviewScene()
    {
        Scene? scene = PreviewScene;
        if (scene == null)
        {
            return;
        }

        EntityHandle shape = scene.CreateEntity("PreviewShape");
        m_shapeId = scene.GetEntityId(shape);
        m_previewMesh = MaterialPreviewShapes.Build(0);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            ref MeshComponent mc = ref meshes.Add(shape);

            // Runtime built, not an asset.
            mc.Mesh.SetDirect(m_previewMesh);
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

            // A lone shape has nothing to shadow.
            light.CastsShadows = false;
        }
    }

    /// Builds a runtime material from the source, as the resource factory would, and hands it to
    /// the preview entity.
    private void RebuildPreviewMaterial()
    {
        Scene? scene = PreviewScene;
        MaterialAsset? asset = Edited;
        if ((asset == null) || (scene == null) || !PreviewShapeEntity.IsAssigned)
        {
            return;
        }

        MaterialSource src = asset.Source;

        // A shader asset draws under its resource's name (binding it registered the source).
        ShaderResource? shader = m_shader.Get;
        Material material = src.ToMaterial((shader != null) ? shader.Name : src.ShaderName);

        ForgetPreviewTextures();
        if (Context.Resources != null)
        {
            for (int i = 0; (i < src.TextureSlots.Count) && (i < src.TextureIds.Count); i++)
            {
                if (src.TextureIds[i] == Guid.Empty)
                {
                    continue;
                }

                Proxy<Texture> proxy = Context.Resources.Bind<Texture>(src.TextureIds[i]);
                proxy.Retain();

                Texture? texture = proxy.Get;
                TextureViewHandle view = (texture != null)
                    ? texture.View
                    : TextureViewHandle.Invalid;
                m_previewTextures.Add(proxy);
                m_previewTextureViews.Add(view);
                if (view.IsValid)
                {
                    material.SetDefaultTexture(src.TextureSlots[i], view);
                }
            }
        }

        m_previewMaterial = material;

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(PreviewShapeEntity))
        {
            ref MeshComponent mc = ref meshes.Edit(PreviewShapeEntity);

            // Direct override.
            mc.SetMaterial(m_previewMaterial);
        }
    }

    private void ForgetPreviewTextures()
    {
        for (int i = 0; i < m_previewTextures.Count; i++)
        {
            Proxy<Texture> proxy = m_previewTextures[i];
            proxy.Forget();
            m_previewTextures[i] = proxy;
        }

        m_previewTextures.Clear();
        m_previewTextureViews.Clear();
    }

    /// Detaches the page's mesh and material from the preview entity, ahead of letting them go.
    private void ClearPreviewOverrides()
    {
        Scene? scene = PreviewScene;
        if ((scene == null) || !PreviewShapeEntity.IsAssigned)
        {
            return;
        }

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(PreviewShapeEntity))
        {
            ref MeshComponent mc = ref meshes.Edit(PreviewShapeEntity);
            mc.Mesh.SetId(Guid.Empty);
            mc.Mesh.SetDirect(null);
            mc.Materials?.Clear();
            mc.MaterialCache = null;
        }
    }

    private void LoadPreviewPref() => MaterialPreviewPrefs.Load(Context.ProjectEditorSettings,
        InstanceId, ref m_previewShape, ref m_previewMeshGuid);

    private void SavePreviewPref()
    {
        if (MaterialPreviewPrefs.Save(Context.ProjectEditorSettings, InstanceId, m_previewShape,
            m_previewMeshGuid))
        {
            Context.RequestProjectEditorSettingsSave();
        }
    }

    /// Puts the chosen mesh of the project, or the chosen shape, on the preview entity and frames
    /// the camera on it.
    private void ApplyPreviewMesh()
    {
        Scene? scene = PreviewScene;
        if ((scene == null) || !PreviewShapeEntity.IsAssigned)
        {
            return;
        }

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !meshes.Has(PreviewShapeEntity))
        {
            return;
        }

        ref MeshComponent mc = ref meshes.Edit(PreviewShapeEntity);
        if ((m_previewMeshGuid != Guid.Empty) && (Context.Resources != null))
        {
            mc.Mesh.SetDirect(null);
            m_previewMesh = null;
            mc.Mesh.SetId(m_previewMeshGuid);
            mc.Mesh.Bind(Context.Resources);
            FramePreview();
            return;
        }

        StaticMesh built = MaterialPreviewShapes.Build(m_previewShape);
        mc.Mesh.SetId(Guid.Empty);

        // Runtime built, not an asset.
        mc.Mesh.SetDirect(built);
        m_previewMesh = built;
        FramePreview();
    }

    // The restore gave the preview shape back without the mesh and material the page set on it
    // directly: both set again, the camera left where the user put it.
    public override void OnScenesRestored()
    {
        Scene? scene = PreviewScene;
        MeshComponentManager? meshes = scene?.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !meshes.Has(PreviewShapeEntity))
        {
            return;
        }

        ref MeshComponent mc = ref meshes.Edit(PreviewShapeEntity);
        if ((m_previewMeshGuid == Guid.Empty) || (Context.Resources == null))
        {
            mc.Mesh.SetDirect(m_previewMesh);
        }
        else
        {
            mc.Mesh.Bind(Context.Resources);
        }

        RebuildPreviewMaterial();
    }

    /// The orbit camera framed on what the preview shows.
    private void FramePreview()
    {
        Scene? scene = PreviewScene;
        MeshComponentManager? meshes = scene?.GetSystem<MeshComponentManager>();
        StaticMesh? mesh = null;
        if ((meshes != null) && PreviewShapeEntity.IsAssigned && meshes.Has(PreviewShapeEntity))
        {
            mesh = meshes.Get(PreviewShapeEntity).Mesh.Get;
        }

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
