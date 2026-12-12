using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Editor.Scene;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Render.Pipeline;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Render;

/// A profile's values as the grid shows them: its settings type's fields, the block's own left out
/// (those marked [SceneOnly]: its source, its profile reference), which are a scene's and not a
/// profile's.
public sealed class ProfileValuesSource : IPropertySource
{
    private readonly Forwarder m_forwarder;
    private readonly FieldPropertySource m_inner;

    /// The top-level fields left out, by name.
    private readonly List<string> m_skipped = [];

    /// Over the values of `type` that `resolve` finds; `commit` writes an edit (both taken, as a
    /// FieldPropertySource takes them).
    [RequiresUnreferencedCode("Reads the values' fields by reflection.")]
    public ProfileValuesSource(Type type, FieldValueResolver resolve, FieldValueCommitter commit,
        Diligent.Resource.ResourceManager? resources)
    {
        ArgumentNullException.ThrowIfNull(type);

        m_forwarder = new Forwarder(this);
        m_inner = new FieldPropertySource(type, 1, resolve, commit, resources)
        {
            Client = m_forwarder,
        };

        foreach (System.Reflection.FieldInfo field in type.GetFields())
        {
            if (System.Reflection.CustomAttributeExtensions
                    .GetCustomAttribute<SceneOnlyAttribute>(field) != null)
            {
                m_skipped.Add(field.Name);
            }
        }
    }

    /// Told whenever the values change under it: a gesture's previews (written in place as they go)
    /// and its cancel, which the field source writes without a word, or a values change it tells;
    /// the page's preview follows them.
    public System.Action? OnValuesWritten { get; set; }

    public override int ObjectCount => m_inner.ObjectCount;

    /// The values found again, the grid told (an undo wrote them behind the source).
    public void Refresh() => m_inner.Refresh();

    /// Lets the inner source go, as the Beef's destructor did: the page drops this one when its
    /// grid has let go of its rows.
    public void Detach() => m_inner.Client = null;

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        if (!parent.IsEmpty)
        {
            m_inner.GetProperties(parent, outInfos);
            return;
        }

        List<PropertyInfo> all = [];
        m_inner.GetProperties(parent, all);
        foreach (PropertyInfo info in all)
        {
            if (!Skipped(info.Name))
            {
                outInfos.Add(info);
            }
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex) =>
        m_inner.GetValue(path, objectIndex);

    public override void BeginEdit(ReadOnlySpan<char> path) => m_inner.BeginEdit(path);

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        m_inner.PreviewEdit(path, write);
        ValuesWritten();
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write) =>
        m_inner.CommitEdit(path, write);

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        bool editing = m_inner.Editing;
        m_inner.CancelEdit(path);
        if (editing)
        {
            // The values back, the preview with them.
            ValuesWritten();
        }
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit) =>
        m_inner.EditList(path, edit);

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex) =>
        m_inner.GetDefault(path, objectIndex);

    public override bool Revert(ReadOnlySpan<char> path) => m_inner.Revert(path);

    public override string GetRevertText(ReadOnlySpan<char> path) => m_inner.GetRevertText(path);

    public override string CopyValue(ReadOnlySpan<char> path) => m_inner.CopyValue(path);

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason) => m_inner.PasteValue(path, text, out reason);

    private void ValuesWritten()
    {
        NotifyValuesChanged();
        OnValuesWritten?.Invoke();
    }

    private bool Skipped(string name)
    {
        foreach (string skipped in m_skipped)
        {
            if (string.Equals(skipped, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// What the field source tells reaches this one's client.
    private sealed class Forwarder : IPropertySourceClient
    {
        private readonly ProfileValuesSource m_owner;

        internal Forwarder(ProfileValuesSource owner) => m_owner = owner;

        public void OnPropertiesChanged() => m_owner.NotifyPropertiesChanged();

        public void OnValuesChanged() => m_owner.ValuesWritten();
    }
}

/// Edits a settings asset shown beside a preview (any PreviewedSettingsAsset): a profile (an
/// Environment Profile, a Post Process Profile), whose values the preview scene's block takes, or a
/// quality level (a Render Quality), which the preview is drawn at, on its own view. On the preview
/// pages' markup (Data/Editor/PreviewPage.xml): a preview rendered with the profile applied, beside
/// the profile's values, the rows a scene's settings show (the block's own fields, its source and
/// its profile, left out, as they are a scene's). The preview is a built-in scene (a ground,
/// spheres of a few materials, a cube and a sun) or one of the project's scenes, picked on the
/// preview's bar, since a shared profile is tuned by how it looks in the levels: it loads as the
/// scene page opens it, seen from where that page's camera was left, the profile's values over the
/// scene's own. The choice is remembered per profile (ProfilePreviewSettings). Each edit is one
/// undo step; Save writes the asset and cooks it, so every scene using the profile picks the change
/// up.
[SuppressMessage("Reliability", "CA1001",
    Justification = "The pane and its viewport live as long as the page; OnClose and Detach drop them, as the Beef's destructor did.")]
public sealed class SettingsProfilePage : AssetObjectPage
{
    public const string MarkupPath = "Editor/PreviewPage.xml";

    private readonly PreviewPane? m_pane;

    /// The preview's bar holds it; the page keeps it to show what is picked.
    private readonly AssetPickerSlot? m_sceneSlot;

    /// The values' rows; the base's sections let go of them first (ClearSections).
    private readonly ProfileValuesSource? m_values;

    /// The preview's entities that draw the page's own meshes and materials, detached before those
    /// go.
    private readonly List<EntityHandle> m_previewEntities = [];

    /// OWNED: runtime built, never assets.
    private readonly List<StaticMesh> m_previewMeshes = [];
    private readonly List<Material> m_previewMaterials = [];

    /// The project scene the profile is previewed on; nil is the built-in one.
    private Guid m_previewSceneId;

    /// Where the level the preview was drawn at was given, cleared on close (borrowed; null when
    /// none was).
    private RenderSubsystem? m_previewLevelRender;
    private object? m_previewLevelKey;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads the asset's and the values' fields by reflection.")]
    public SettingsProfilePage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(PreviewedSettingsAsset), MarkupPath)
    {
        // The asset holds its values in a wrapper; the rows are the values', as a scene's show them.
        HideAssetRows();

        PreviewedSettingsAsset? profile = Profile;
        if (profile != null)
        {
            m_values = new ProfileValuesSource(profile.ValuesType,
                index => Profile?.ValuesObject,
                apply => EditWhole("edit_settings_profile", edited =>
                {
                    // The whole asset before and after, one undo step; its apply tells the page.
                    if (edited is PreviewedSettingsAsset target)
                    {
                        apply(0, target.ValuesObject);
                    }
                }), context.Resources)
            {
                // The preview scene follows the values as they change, a slider's drag included
                // (the old page's did; the commit alone left the scene still until the release).
                OnValuesWritten = ApplyPreview,
            };

            string title = "Values";
            DisplayNameAttribute? named = System.Reflection.CustomAttributeExtensions
                .GetCustomAttribute<DisplayNameAttribute>(profile.ValuesType);
            if (named != null)
            {
                title = named.Name;
            }

            AddSection("values", title, m_values);
        }

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "profile.preview")
            {
                OnFrame = FramePreview,
            };

            // The scene the profile is previewed on: the built-in one, or one of the project's.
            m_sceneSlot = new AssetPickerSlot();
            m_sceneSlot.AddClass("preview-slot");
            m_sceneSlot.Tooltip = PreviewsQualityLevel
                ? "A scene of the project to preview the level in (the built-in one when none); kept for this level"
                : "A scene of the project to preview the profile in (the built-in one when none); kept for this profile";

            ResourceRefServices? refs = Services.Refs;
            m_sceneSlot.AcceptTypesOf(refs, typeof(SceneDocument));
            if (refs?.Pick != null)
            {
                m_sceneSlot.SetOnPick(() => refs.Pick(m_sceneSlot.AcceptedTypes, m_previewSceneId,
                    SetPreviewScene));
            }

            m_sceneSlot.SetOnClear(() => SetPreviewScene(Guid.Empty));
            m_sceneSlot.SetOnDropped(SetPreviewScene);
            m_pane.AddControl(m_sceneSlot);
        }

        LoadPreviewPref();
        LoadPreviewContent();
        ShowScene();
        if ((m_pane != null) && !LoadFailed)
        {
            m_pane.Show();
        }
    }

    /// The scene the profile is previewed on (nil: the built-in one).
    public Guid PreviewSceneId => m_previewSceneId;

    /// The profile's rows (its values, the scene's own fields left out); null when it did not read.
    public IPropertySource? Rows => m_values;

    public PreviewPane? Pane => m_pane;

    /// How often the values were given to the preview scene (a test has no scene to look at).
    public int PreviewsApplied { get; private set; }

    /// Whether the asset is a quality level, which the preview is drawn at (not a profile its scene
    /// takes).
    public bool PreviewsQualityLevel => ObjectAs<RenderQualityAsset>() != null;

    private PreviewedSettingsAsset? Profile => ObjectAs<PreviewedSettingsAsset>();

    private PreviewViewport? Preview => m_pane?.Viewport;

    /// Previews on another scene (nil: the built-in one): the preview reloads, and the choice is
    /// remembered for this profile.
    [RequiresUnreferencedCode("Loads a scene, which reads its components by reflection.")]
    public void SetPreviewScene(Guid scene)
    {
        if (scene == m_previewSceneId)
        {
            return;
        }

        m_previewSceneId = scene;
        LoadPreviewContent();
        SavePreviewPref();
        ShowScene();
    }

    /// An edit of the values' property `path` to `write`, as the grid commits one.
    public void EditValue(string path, PropertyWrite write)
    {
        if (m_values == null)
        {
            return;
        }

        m_values.BeginEdit(path);
        m_values.CommitEdit(path, write);
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, dt);
        m_pane?.Update(dt);

        // A quality level is what the preview is drawn at, on its own view: given every frame, so
        // an edit (or an undo behind the values) shows at once.
        RenderQualityAsset? level = ObjectAs<RenderQualityAsset>();
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if ((level != null) && (render != null) && (Preview != null))
        {
            m_previewLevelKey = Preview.ViewportKey;
            m_previewLevelRender = render;
            render.SetViewportQuality(m_previewLevelKey, level.Values);
        }
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        m_pane?.Render(ref frame);
    }

    public override void OnClose()
    {
        if ((m_previewLevelRender != null) && (m_previewLevelKey != null))
        {
            // The key is the preview's, about to go.
            m_previewLevelRender.ClearViewportQuality(m_previewLevelKey);
            m_previewLevelRender = null;
            m_previewLevelKey = null;
        }

        m_pane?.Close();
    }

    /// A scene's save wrote a profile-mode edit to the asset: show what is stored now.
    public override void OnAssetExternallyModified() => _ = ReadAgain();

    /// THE BEEF'S DESTRUCTOR did this: the grid's sections let go of the values' rows, the
    /// preview's entities let go of the page's meshes and materials, and the pane goes with its
    /// scene.
    public override void Detach()
    {
        ClearSections();
        m_values?.Detach();
        ClearPreviewOverrides();
        base.Detach();
    }

    protected override void OnObjectChanged()
    {
        // An undo, or a read again, wrote them behind the source.
        m_values?.Refresh();
        ApplyPreview();
    }

    private void FramePreview()
    {
        PreviewViewport? preview = Preview;
        if ((preview?.Scene != null)
            && SceneLoading.SceneWorldBounds(preview.Scene, out AABB bounds))
        {
            preview.Frame(bounds.Center(), Length(bounds.Extents()));
        }
    }

    private void ApplyPreview()
    {
        PreviewsApplied++;

        // A profile's values are the preview scene's block's; a quality level is drawn at instead
        // (OnUpdate), the scene's own blocks kept.
        Diligent.Scenes.Scene? scene = Preview?.Scene;
        if ((scene != null) && (Profile is SettingsProfileAsset profile))
        {
            _ = ProfilePreview.PreviewInScene(profile, scene, Context.Resources);
        }
    }

    private void ShowScene()
    {
        if (m_sceneSlot == null)
        {
            return;
        }

        ResourceRefServices? refs = Services.Refs;
        if ((m_previewSceneId != Guid.Empty) && (refs?.Describe != null))
        {
            ResourceRefShown shown = new ResourceRefShown();
            if (refs.Describe(m_previewSceneId, shown))
            {
                m_sceneSlot.SetValue(shown.Name);
                m_sceneSlot.SetGlyph(shown.Glyph, shown.GlyphClass);
                return;
            }
        }

        // The built-in scene.
        m_sceneSlot.SetValue(string.Empty);
    }

    /// The preview's content: the picked scene, loaded and seen from where its page's camera was
    /// left (else framed whole), or the built-in scene when none is picked or it is gone.
    [RequiresUnreferencedCode("Loads a scene, which reads its components by reflection.")]
    private void LoadPreviewContent()
    {
        PreviewViewport? preview = Preview;
        if (preview == null)
        {
            return;
        }

        // The built-in content draws the page's own meshes and materials: detached and freed before
        // the scene that holds it goes.
        ClearPreviewOverrides();
        m_previewEntities.Clear();
        m_previewMeshes.Clear();
        m_previewMaterials.Clear();

        Diligent.Scenes.Scene? scene = preview.ResetScene();
        if (scene == null)
        {
            return;
        }

        Instance? document = ((m_previewSceneId != Guid.Empty) && (Context.Project != null))
            ? Context.Project.SourceDb.GetInstance(m_previewSceneId)
            : null;

        bool loaded = false;
        if (document != null)
        {
            loaded = SceneLoading.LoadEditorScene(Context, document, scene).IsOk;
            if (!loaded)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: profile '{Title}': preview scene '{document.Name}' did not load, showing the built-in one");
                scene = preview.ResetScene();
                if (scene == null)
                {
                    return;
                }
            }
        }

        EditorCamera camera = preview.Camera;
        if (loaded)
        {
            // From where that scene's page left its camera, else the whole scene in view.
            SceneViewPref? view = SceneViewPrefs.Find(Context.ProjectEditorSettings,
                m_previewSceneId);
            if ((view != null) && view.HasCamera)
            {
                camera.Position = view.Camera!.Position;
                camera.Yaw = view.Camera.Yaw;
                camera.Pitch = view.Camera.Pitch;
                camera.FocusDistance = view.Camera.FocusDistance;
            }
            else if (SceneLoading.SceneWorldBounds(scene, out AABB bounds))
            {
                camera.FrameSphere(bounds.Center(), Length(bounds.Extents()), camera.FovY, false);
            }
        }
        else
        {
            camera.Position = new Float3(0.0f, 1.7f, 5.0f);
            camera.LookAt(new Float3(0.0f, 0.5f, 0.0f));
            BuildPreviewScene();
        }

        ApplyPreview();
    }

    private void LoadPreviewPref()
    {
        SettingsStore? store = Context.ProjectEditorSettings;
        ProfilePreviewSettings? section = store?.Find<ProfilePreviewSettings>();
        if (section != null)
        {
            m_previewSceneId = section.SceneFor(InstanceId);
        }
    }

    private void SavePreviewPref()
    {
        SettingsStore? store = Context.ProjectEditorSettings;
        if (store == null)
        {
            return;
        }

        store.Section<ProfilePreviewSettings>().Set(InstanceId, m_previewSceneId);
        store.MarkChanged<ProfilePreviewSettings>();
        Context.RequestProjectEditorSettingsSave();
    }

    private void BuildPreviewScene()
    {
        Diligent.Scenes.Scene? scene = Preview?.Scene;
        MeshComponentManager? meshes = scene?.GetSystem<MeshComponentManager>();
        if ((scene == null) || (meshes == null))
        {
            return;
        }

        // Runtime built content, owned by the page: the components draw it directly. Colours are
        // sRGB, as entered everywhere.
        void Place(string name, StaticMesh mesh, Material material, Float3 position)
        {
            EntityHandle entity = scene.CreateEntity(name);
            scene.SetLocalTransform(entity, new Transform { Position = position });

            ref MeshComponent mc = ref meshes.Add(entity);
            mc.Mesh.SetDirect(mesh);
            mc.SetMaterial(material);
            m_previewEntities.Add(entity);
            m_previewMaterials.Add(material);
        }

        StaticMesh ground = Primitives.Plane(14.0f, 14.0f);
        StaticMesh sphere = Primitives.Sphere(0.5f, 48, 24);
        StaticMesh cube = Primitives.Cube(0.8f);
        m_previewMeshes.Add(ground);
        m_previewMeshes.Add(sphere);
        m_previewMeshes.Add(cube);

        Place("Ground", ground, MaterialPresets.CreatePbr("preview.ground",
            new Float4(0.55f, 0.55f, 0.55f, 1), 0.0f, 0.9f), new Float3(0.0f, 0.0f, 0.0f));
        Place("Matte", sphere, MaterialPresets.CreatePbr("preview.matte",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.6f), new Float3(-1.2f, 0.5f, 0.0f));
        Place("Metal", sphere, MaterialPresets.CreatePbr("preview.metal",
            new Float4(0.95f, 0.8f, 0.45f, 1), 1.0f, 0.3f), new Float3(0.0f, 0.5f, 0.0f));
        Place("Gloss", sphere, MaterialPresets.CreatePbr("preview.gloss",
            new Float4(0.8f, 0.15f, 0.12f, 1), 0.0f, 0.1f), new Float3(1.2f, 0.5f, 0.0f));
        Place("Cube", cube, MaterialPresets.CreatePbr("preview.cube",
            new Float4(0.3f, 0.45f, 0.75f, 1), 0.0f, 0.7f), new Float3(2.6f, 0.4f, -0.8f));

        EntityHandle sun = scene.CreateEntity("Sun");
        scene.SetLocalTransform(sun, new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.6f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.9f),
        });

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            // The profile's shadow reach and fade show on the ground.
            lights.Add(sun).CastsShadows = true;
        }
    }

    /// Detaches the page's meshes and materials from the preview's entities, ahead of letting them
    /// go.
    private void ClearPreviewOverrides()
    {
        Diligent.Scenes.Scene? scene = Preview?.Scene;
        MeshComponentManager? meshes = scene?.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        foreach (EntityHandle entity in m_previewEntities)
        {
            if (!meshes.Has(entity))
            {
                continue;
            }

            ref MeshComponent mc = ref meshes.Edit(entity);
            mc.Mesh.SetDirect(null);
            mc.Materials?.Clear();
            mc.MaterialCache = null;
        }
    }
}
