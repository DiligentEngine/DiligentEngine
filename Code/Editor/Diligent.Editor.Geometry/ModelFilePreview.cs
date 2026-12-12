using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Animation;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ModelPreview;
using Diligent.Editor.Preview;
using Diligent.Engine.Models;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.ModelImporter;
using Diligent.Models;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using ImageData = Diligent.Imaging.Image;
using ImageIO = Diligent.Image.IO.ImageIO;
using ItemId = System.UInt64;
using Label = Diligent.GUI.Label;
using MaterialRef = Diligent.Resource.Ref<Diligent.Materials.Material>;
using Panel = Diligent.GUI.Panel;
using static Diligent.Core.Math;

namespace Diligent.Editor.Geometry;

// The import window's preview of a model file: the model live in a PreviewViewport (orbit, zoom,
// Frame), with its clips (a picker, play and pause) and its skeleton drawn over it on request; and
// the facts the file gives (meshes, triangles, materials, textures, bones, clips). It opens through
// Editor.ModelPreview's OpenModel into a cache folder under the project's cache: a model opened
// before binds from there, and one that must be read is read on the editor's task pool, then cooked
// and bound on the main thread, which owns the resources. Without a host (a test) there is no view,
// but the model still opens and its facts show. The window drives it each frame
// (IImportPreviewFrames).

[SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree owns the nodes this holds, and OnClose through StopReading lets "
    + "the model, its cache and the viewport go. A preview is closed by the window, not disposed.")]
public sealed class ModelFilePreview : IImportPreview, IImportPreviewFrames, IImportPartPreview
{
    /// Where the import window's model previews cook, under a project's cache folder.
    public const string CacheFolder = "ModelPreviews";

    private readonly string m_path;
    private readonly Node m_root;
    private readonly OpenModel m_open = new OpenModel();
    private readonly ModelInstance m_instance = new ModelInstance();
    private readonly List<string> m_facts = [];
    private readonly List<string> m_clipNames = [];
    private readonly List<Float4x4> m_bonePoses = [];

    /// The bones' rest, when no clip plays.
    private readonly List<BoneTransform> m_bindPoses = [];

    /// The skeleton's bones in a tree for its details, and the bone chosen there (drawn apart).
    private readonly List<int> m_boneRows = [];

    /// The file's import settings (borrowed: the window keeps them past this), and each mesh's own
    /// materials while the import leaves them out (it draws the default then).
    private readonly ImportOptions? m_options;
    private readonly List<(EntityHandle Entity, List<MaterialRef> Materials)> m_keptMaterials = [];

    /// The copies drawn without a texture left out, by the material each is of (null: it uses none
    /// of them). A change's copies are kept, retired, until this goes after the GPU is done (the
    /// frames in flight may draw them).
    private readonly List<(Diligent.Materials.Material From, Diligent.Materials.Material? Copy)>
        m_stripped = [];

    private readonly List<Diligent.Materials.Material> m_retired = [];

    // The tree's.
    private readonly ComboBox m_clips;
    private readonly ToolButton m_play;
    private readonly ToolButton m_skeleton;
    private readonly Label m_message;
    private readonly Node m_bar;
    private readonly Node m_stage;

    /// Null without a host.
    private readonly PreviewViewport? m_viewport;
    private readonly IDevice? m_device;

    /// What it runs on; borrowed: it outlives this.
    private readonly TaskPool? m_pool;

    /// The part the window asked to show alone (shown once the model is in), and what showing it
    /// changed, to undo for the whole file.
    private bool m_showsPart;
    private ImportResourceKind m_partKind = ImportResourceKind.Asset;
    private string m_partName = string.Empty;
    private EntityHandle m_sphere = EntityHandle.Invalid;

    /// The sphere a material part is shown on, made the first time.
    private Diligent.Geometry.StaticMesh? m_sphereMesh;

    /// The skeleton part turned the bones on.
    private bool m_bonesByPart;

    /// The model as read, for a texture part's picture: the importer's (borrowed: the window stops
    /// this before it changes or frees it), or the preview's own read.
    private readonly Models.Model? m_imported;
    private Read? m_ownRead;

    /// A texture part's picture, in place of the model's view, made the first time.
    private Node? m_pictureView;
    private ImagePreview? m_picture;

    private TreeModel? m_boneModel;
    private int m_chosenBone = -1;
    private TreeView? m_boneTree;

    /// A material drawn as the default, and one drawn without a texture.
    private bool m_defaultMaterial;
    private bool m_withoutTextures;

    /// What a material left out draws (made the first time).
    private Diligent.Materials.Material? m_fallbackMaterial;

    private ClipPlayback? m_playback;
    private Float3 m_center;
    private float m_radius = 1.0f;

    /// The read and cook it started, cancelled and waited for as it goes.
    private TaskHandle? m_read;
    private System.Action? m_onChanged;

    /// Opens `path` with its cooked files under `cacheRoot`: bound at once when opened before, else
    /// cooked on `tasks` (borrowed: it outlives this) from `imported` (the model the importer read;
    /// borrowed: the window stops this before it changes or frees it, StopReading), else read and
    /// cooked there. `services` give the host and GUI the view needs (no host: no view); borrowed.
    /// `options` (the file's import settings, which outlive this) say what the import leaves out:
    /// materials left out draw the default.
    public ModelFilePreview(string path, string cacheRoot, TaskPool tasks,
        AssetPageServices services, Models.Model? imported = null, ImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(services);

        m_path = path;

        // Kept whichever way it opens: a texture's picture comes from it.
        m_imported = imported;
        m_options = options;

        Panel panel = new Panel();
        panel.AddClass("import-model");

        Panel bar = new Panel();
        bar.AddClass("panel-toolbar");
        m_bar = bar;

        ToolButton frame = Tool("Editor/Icons/frame-selection.svg", "Frame it (F)");
        frame.SetOnClick(Frame);

        ComboBox clipChoice = new ComboBox
        {
            Tooltip = "The clip it plays",
        };

        clipChoice.AddClass("import-model-clip");
        clipChoice.SetOnSelectionChanged(index =>
        {
            if ((m_playback != null) && (index >= 0))
            {
                m_playback.Select(index);
            }

            ShowPlay();
        });

        ToolButton playButton = Tool("Editor/Icons/pause.svg", "Play or pause the clip");
        playButton.SetOnClick(() =>
        {
            m_playback?.SetPlaying(!m_playback.Playing);
            ShowPlay();
        });

        ToolButton bones = Tool("Editor/Icons/character.svg", "Draw the bones over the model");
        bones.IsToggle = true;
        m_clips = clipChoice;
        m_play = playButton;
        m_skeleton = bones;
        _ = bar.AddChild(frame);
        _ = bar.AddChild(clipChoice);
        _ = bar.AddChild(playButton);
        _ = bar.AddChild(bones);

        Panel stagePanel = new Panel();
        stagePanel.AddClass("import-model-stage");
        m_stage = stagePanel;

        Label text = new Label();
        text.AddClasses("state-text import-model-message");
        m_message = text;

        _ = panel.AddChild(bar);
        _ = panel.AddChild(stagePanel);
        _ = panel.AddChild(text);
        m_root = panel;

        // None until it opens.
        ShowClips();

        if (services.Host != null)
        {
            m_device = services.Host.Graphics?.Raw;
            m_viewport = new PreviewViewport(services.Host, services.Gui, "import.model.preview");

            // So its clip plays.
            m_viewport.SetSimulationEnabled(true);
            _ = m_stage.AddChild(m_viewport.View);
            Light();
        }

        m_pool = tasks;
        Start(cacheRoot, tasks, imported);
    }

    public Node View => m_root;

    public IReadOnlyList<string> Facts => m_facts;

    /// The clips the picker lists, by name.
    public IReadOnlyList<string> Clips => m_clipNames;

    // For tests.

    /// Whether the model opened (cooked or from the cache, and bound).
    public bool IsOpen => m_open.IsOpen;

    /// Whether a texture's picture shows in place of the model.
    public bool ShowsPicture => (m_pictureView != null) && m_pictureView.Displayed;

    /// Whether the model draws the default material for a material left out of the import.
    public bool DrawsDefaultMaterial => m_defaultMaterial;

    /// Whether the model draws a material without a texture left out of the import.
    public bool DrawsWithoutTextures => m_withoutTextures;

    /// Whether its parts are loading (it binds once they are in).
    public bool IsLoading => m_open.IsLoading;

    /// The bone chosen in the skeleton's tree (-1: none).
    public int ChosenBone => m_chosenBone;

    public void SetOnChanged(System.Action? onChanged) => m_onChanged = onChanged;

    public void OnUpdate(IApplicationHost host, float dt)
    {
        if (m_open.IsLoading)
        {
            // Its parts finish a few a frame; it binds once they are in.
            UpdateLoading();
        }
        else
        {
            // The model's textures finish loading.
            m_open.Resources?.Pump();
        }

        if (m_viewport == null)
        {
            return;
        }

        if (m_viewport.Update(dt))
        {
            // F over the view.
            Frame();
        }

        DrawSkeleton();
        ShowPlay();
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_viewport?.RenderFrame(ref frame);

    /// The file's settings changed: the model drawn as it will import (materials left out draw the
    /// default material).
    public void OnSettingsChanged() => ShowAsImported();

    /// Before the import changes the importer's model, or another importer frees it: the cook stops
    /// at its next item, and is waited for. It then never opens.
    public void StopReading()
    {
        if ((m_read != null) && (m_pool != null))
        {
            m_read.Cancel();
            m_pool.Wait(m_read);
        }
    }

    /// Runs its pool and its loading to the end, as frames would, without a host (tests).
    public void FinishLoading()
    {
        for (int frame = 0; frame < 100000; frame++)
        {
            m_pool?.Finish();
            if (!m_open.IsLoading)
            {
                break;
            }

            UpdateLoading();
        }
    }

    /// The skeleton's bones in a tree; choosing one draws the bones with it apart.
    public Node? PartView(ImportPlanEntry part)
    {
        ArgumentNullException.ThrowIfNull(part);

        return (part.Kind == ImportResourceKind.Skeleton) ? BoneView() : null;
    }

    /// Chooses `bone` as the tree does: drawn apart, the bones turned on to see it.
    public void ChooseBone(int bone)
    {
        m_chosenBone = bone;
        if ((bone >= 0) && !m_skeleton.Checked)
        {
            // To see it.
            m_skeleton.Checked = true;
            m_bonesByPart = true;
        }
    }

    /// A part alone: a mesh by itself, a material on a sphere, the skeleton's bones over the model,
    /// a clip playing on it, a texture's picture in place of the model. False for a collision shape
    /// (the preview's cook makes none), and for a texture when the model was not read here (bound
    /// from the preview's cache). Asked before the model is in, it is shown once it is.
    public bool ShowPart(ImportPlanEntry part)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (part.Kind == ImportResourceKind.Texture)
        {
            // Its picture, from the model as read: shown now, or not at all (nothing read here).
            ShowWholeModel();
            m_showsPart = ShowTexture(part.SourceName);
            if (m_showsPart)
            {
                m_partKind = part.Kind;
                m_partName = part.SourceName;
            }

            return m_showsPart;
        }

        if ((part.Kind != ImportResourceKind.Mesh) && (part.Kind != ImportResourceKind.Material)
            && (part.Kind != ImportResourceKind.Skeleton)
            && (part.Kind != ImportResourceKind.AnimationClip))
        {
            ShowWhole();

            // A collision shape: the preview's cook makes none, so the whole model stays.
            return false;
        }

        m_partKind = part.Kind;
        m_partName = part.SourceName;
        m_showsPart = true;

        // Or once the model is in (Opened).
        ApplyPart();
        return true;
    }

    public void ShowWhole()
    {
        m_showsPart = false;
        ShowWholeModel();
    }

    /// Lets the model, its cache and the viewport go, after the GPU has finished the frames that
    /// still draw its textures. WHERE THE BEEF HAD A DESTRUCTOR: the window calls this.
    public void Close()
    {
        if (m_read != null)
        {
            // What the cook reads, the importer's model, is not ours to outlive.
            StopReading();
            m_read = null;
        }

        // The frames in flight still draw the model's textures, so the GPU finishes them before the
        // model releases them.
        m_device?.WaitIdle();
        m_playback = null;
        m_viewport?.Shutdown();
        m_open.Close();
        m_ownRead = null;

        // After the GPU is done (above): the materials it drew in place of the model's.
        m_stripped.Clear();
        m_retired.Clear();
        m_fallbackMaterial = null;
        DropBoneTree();
        m_boneModel = null;
    }

    /// Whether `list` holds `item`, by reference.
    private static bool Holds(List<object> list, object item)
    {
        foreach (object each in list)
        {
            if (ReferenceEquals(each, item))
            {
                return true;
            }
        }

        return false;
    }

    /// Whether `entity` is `root` or under it.
    private static bool Under(Scene level, EntityHandle entity, EntityHandle root)
    {
        for (EntityHandle e = entity; level.IsValid(e); e = level.GetParent(e))
        {
            if (e == root)
            {
                return true;
            }
        }

        return false;
    }

    /// A tool button of `icon`, said by `tooltip`.
    private static ToolButton Tool(string icon, string tooltip) => new ToolButton
    {
        Icon = icon,
        Tooltip = tooltip,
    };

    /// A sun from the side, down at about fifty degrees (the render subsystem gives the scene its
    /// default sky).
    private void Light()
    {
        Scene? level = m_viewport?.Scene;
        LightComponentManager? lights = level?.GetSystem<LightComponentManager>();
        if ((level == null) || (lights == null))
        {
            return;
        }

        EntityHandle sun = level.CreateEntity("sun");
        Transform t = new Transform
        {
            Rotation = FromYawPitchRoll(0.6f, -0.9f, 0.0f),
        };

        level.SetLocalTransform(sun, t);

        ref LightComponent light = ref lights.Add(sun);
        light.Type = LightType.Directional;
        light.Intensity = 2.5f;
        light.CastsShadows = true;
    }

    private void Start(string cacheRoot, TaskPool tasks, Models.Model? imported)
    {
        m_message.Text = string.Create(CultureInfo.InvariantCulture,
            $"Reading {ImportPaths.FileNameOf(m_path)}...");

        // As the importer reads it: without the viewer's loose texture rule, which the import does
        // not apply either, so the preview shows what will come in.
        m_open.LooseTextures = false;

        // Its parts decode there, and OnUpdate binds it once they are in.
        m_open.SetTasks(tasks);

        ModelOpenBegun begun = m_open.Begin(m_path, cacheRoot, m_device,
            out ModelOpenOutcome outcome);
        if (begun == ModelOpenBegun.Bound)
        {
            Opened();
            return;
        }

        if (begun == ModelOpenBegun.Loading)
        {
            ShowLoading();
            return;
        }

        if (begun == ModelOpenBegun.Failed)
        {
            Failed(outcome);
            return;
        }

        // Read (unless the importer has) and cooked on the worker, bound here. The cache lives with
        // the open model, which this preview keeps; the importer's read is the window's, which stops
        // the task (StopReading) before it changes or frees that.
        Read result = new Read();
        if (imported != null)
        {
            // Here: this thread reads the model too.
            ModelLibrary.CountModel(imported, result.Stats!);
        }

        ModelCache? cache = m_open.Cache;
        m_read = tasks.Submit(string.Create(CultureInfo.InvariantCulture,
                $"Previewing {ImportPaths.FileNameOf(m_path)}"),

            // On the worker: only the file, `result`, the cache and the importer's model.
            context =>
            {
                ModelStats stats = result.Stats!;
                Models.Model? model = imported;
                if (model == null)
                {
                    result.Outcome = OpenModel.LoadFile(m_path, false, result.Model, stats);
                    if (result.Outcome != ModelOpenOutcome.Opened)
                    {
                        // Arrived says why.
                        return Result.Ok;
                    }

                    model = result.Model;
                }

                if (cache == null)
                {
                    result.Outcome = ModelOpenOutcome.CookFailed;
                    return Result.Ok;
                }

                result.Outcome = OpenModel.Cook(cache, model, stats, out Guid guid,
                    context.Token);
                result.Guid = guid;
                return (result.Outcome == ModelOpenOutcome.Cancelled)
                    ? Result.Fail(ErrorCode.Cancelled)
                    : Result.Ok;
            },

            // On the main thread, which owns the cache's resources, and only while this preview
            // lives (it cancels its task as it goes).
            status => Arrived(result));
    }

    private void Arrived(Read result)
    {
        if (result.Outcome != ModelOpenOutcome.Opened)
        {
            Failed(result.Outcome);
            return;
        }

        if (m_imported == null)
        {
            // The model it read itself, for a texture's picture.
            m_ownRead = result;
        }

        ModelStats? stats = result.Stats;

        // Bind takes it.
        result.Stats = null;

        ModelOpenOutcome bound = m_open.Bind(result.Guid, stats!);
        if (bound == ModelOpenOutcome.Loading)
        {
            ShowLoading();
        }
        else if (bound == ModelOpenOutcome.Opened)
        {
            Opened();
        }
        else
        {
            Failed(bound);
        }
    }

    /// While its parts load: how many are in.
    private void ShowLoading()
    {
        int asked = m_open.PartsAsked;
        int pending = m_open.PartsPending;
        m_message.Text = string.Create(CultureInfo.InvariantCulture,
            $"Loading {((asked > pending) ? (asked - pending) : 0)} of {asked} parts...");
        m_message.Displayed = true;
    }

    /// Once a frame while it loads: binds it when its parts are in.
    private void UpdateLoading()
    {
        if (!m_open.IsLoading)
        {
            return;
        }

        ModelOpenOutcome outcome = m_open.Update();
        if (outcome == ModelOpenOutcome.Loading)
        {
            ShowLoading();
        }
        else if ((outcome == ModelOpenOutcome.Opened) || (outcome == ModelOpenOutcome.FromCache))
        {
            Opened();
        }
        else
        {
            Failed(outcome);
        }
    }

    private void Failed(ModelOpenOutcome outcome)
    {
        m_message.Text = outcome switch
        {
            ModelOpenOutcome.LoadFailed => "The model loaders could not read this file.",
            ModelOpenOutcome.NotFound => "This file is missing.",
            _ => "This model did not cook for the preview; the Console says why.",
        };

        m_message.Displayed = true;
        m_onChanged?.Invoke();
    }

    private void Opened()
    {
        ModelStats stats = m_open.Stats;
        m_facts.Add(string.Create(CultureInfo.InvariantCulture, $"Meshes {stats.Meshes}"));
        m_facts.Add(string.Create(CultureInfo.InvariantCulture, $"Triangles {stats.Triangles}"));
        m_facts.Add(string.Create(CultureInfo.InvariantCulture, $"Materials {stats.Materials}"));
        m_facts.Add(string.Create(CultureInfo.InvariantCulture, $"Textures {stats.Textures}"));
        if (stats.Bones > 0)
        {
            m_facts.Add(string.Create(CultureInfo.InvariantCulture, $"Bones {stats.Bones}"));
        }

        if (stats.Clips.Count != 0)
        {
            m_facts.Add(string.Create(CultureInfo.InvariantCulture,
                $"Clips {stats.Clips.Count}"));
        }

        foreach (string clip in stats.Clips)
        {
            m_clipNames.Add(clip);
            m_clips.AddItem(clip);
        }

        m_message.Text = string.Empty;
        m_message.Displayed = false;
        Place();
        ShowClips();
        ShowAsImported();
        if (m_showsPart)
        {
            ApplyPart();
        }

        m_onChanged?.Invoke();
    }

    /// Puts the bound model in the view, playing its first clip, framed.
    private void Place()
    {
        Scene? level = m_viewport?.Scene;
        if ((level == null) || (m_open.Model == null))
        {
            return;
        }

        ModelInstances.Instantiate(level, m_open.Model,
            ImportPaths.FileNameOf(m_path).ToString(),
            new InstantiateOptions(), m_instance);
        m_playback = new ClipPlayback(level, m_instance.Root, m_open.Model);
        m_playback.SetLooping(true);
        MeasureBounds(level);
        Frame();

        // There at once, with no glide on opening.
        m_viewport!.Camera.Advance(1000.0f);
    }

    private void MeasureBounds(Scene level)
    {
        m_center = Float3.Zero;
        m_radius = 1.0f;

        MeshComponentManager? meshes = level.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !level.IsValid(m_instance.Root))
        {
            return;
        }

        AABB bounds = AABB.Empty();
        meshes.ForEach((ref MeshComponent component, EntityHandle entity) =>
        {
            Diligent.Geometry.StaticMesh? mesh = component.Mesh.Get;
            if ((mesh == null) || !mesh.Bounds.IsValid()
                || !Under(level, entity, m_instance.Root))
            {
                return;
            }

            bounds = Merge(bounds, TransformAABB(mesh.Bounds, level.ComposeWorldMatrix(entity)));
        });

        if (!bounds.IsValid())
        {
            return;
        }

        m_center = (bounds.Min + bounds.Max) * 0.5f;
        m_radius = System.Math.Max(Length(bounds.Max - bounds.Min) * 0.5f, 0.01f);
    }

    /// The framing: the clip range follows the model, so a small prop and a large building are both
    /// in reach.
    private void Frame()
    {
        if (m_viewport == null)
        {
            return;
        }

        Camera.EditorCamera camera = m_viewport.Camera;
        camera.NearZ = System.Math.Max(m_radius * 0.05f, 0.0001f);
        camera.FarZ = System.Math.Max(m_radius * 100.0f, 50.0f);
        m_viewport.Frame(m_center, m_radius);
    }

    private void ShowClips()
    {
        bool any = (m_clipNames.Count != 0) && (m_playback != null) && m_playback.HasClips;
        if (any)
        {
            m_clips.SelectedIndex = System.Math.Max(m_playback!.Selected, 0);
        }

        m_clips.Displayed = any;
        m_play.Displayed = any;
        m_skeleton.Displayed = m_instance.Skinned.Count != 0;
        ShowPlay();
    }

    private void ShowPlay()
    {
        bool playing = (m_playback != null) && m_playback.Playing;
        m_play.Icon = playing ? "Editor/Icons/pause.svg" : "Editor/Icons/play.svg";
    }

    /// The skeleton: a line from each bone to its parent, in the current pose.
    private void DrawSkeleton()
    {
        if (!m_skeleton.Checked || (m_viewport == null) || !m_viewport.IsValid
            || (m_instance.Skinned.Count == 0) || (m_open.Model == null))
        {
            return;
        }

        Skeleton? bones = m_open.Model.Skeleton.Get;
        if (bones == null)
        {
            return;
        }

        int count = bones.BoneCount;
        AnimationPlayer? player = m_playback?.Player;
        ReadOnlySpan<BoneTransform> poses = (player != null)
            ? player.GetFinalPoses()
            : default;
        if (poses.Length < count)
        {
            while (m_bindPoses.Count > count)
            {
                m_bindPoses.RemoveAt(m_bindPoses.Count - 1);
            }

            while (m_bindPoses.Count < count)
            {
                m_bindPoses.Add(new BoneTransform());
            }

            for (int b = 0; b < count; b++)
            {
                m_bindPoses[b] = bones.GetBone(b)?.LocalBindPose ?? new BoneTransform();
            }

            poses = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_bindPoses);
        }

        Float4x4 model = m_viewport.Scene!.ComposeWorldMatrix(m_instance.Skinned[0]);

        // Over the mesh.
        AnimationPreview.DrawSkeletonBones(m_viewport.SceneDebugDraw, bones, poses, m_bonePoses,
            model, m_chosenBone, true);
    }

    /// The skeleton's bones in a tree, for its details: choosing one draws it apart, the bones on.
    /// Null before the model is in, or with no bones.
    private Panel? BoneView()
    {
        Skeleton? bones = m_open.Model?.Skeleton.Get;
        if ((bones == null) || (bones.BoneCount == 0))
        {
            return null;
        }

        // The one shown before, in a detail gone or going.
        DropBoneTree();
        m_boneModel ??= new TreeModel();
        AnimationPreview.FillBoneTree(m_boneModel, m_boneRows, bones);

        Panel panel = new Panel();
        panel.AddClass("import-part-view");

        Label heading = new Label
        {
            Text = "Its bones",
        };

        heading.AddClass("import-part-kind");

        TreeView tree = new TreeView();
        tree.AddClasses("tree import-bone-tree");
        tree.Model = m_boneModel;
        for (int node = 0; node < m_boneRows.Count; node++)
        {
            tree.SetIdExpanded((ItemId)node, true);
        }

        for (int node = 0; node < m_boneRows.Count; node++)
        {
            if (m_boneRows[node] == m_chosenBone)
            {
                tree.SetSelectedIds([(ItemId)node]);
            }
        }

        tree.SetOnSelectionChanged(index =>
        {
            int node = index.IsValid ? (int)index.InternalId : m_boneRows.Count;
            ChooseBone(((node >= 0) && (node < m_boneRows.Count)) ? m_boneRows[node] : -1);
        });

        m_boneTree = tree;
        _ = panel.AddChild(heading);
        _ = panel.AddChild(tree);
        return panel;
    }

    /// The bone tree last shown lets go of the model and of this.
    private void DropBoneTree()
    {
        if (m_boneTree == null)
        {
            return;
        }

        m_boneTree.SetOnSelectionChanged(null);
        m_boneTree.Model = null;
        m_boneTree = null;
    }

    /// Draws the model as the import will make it, from the file's settings and the plan as the
    /// review stands (the settings' selection): a material left out (all of them, or one) draws the
    /// default material, and a texture left out (all, or one) is drawn without, on a copy of each
    /// material that uses it, the bound materials untouched. Undone and done again on each change.
    private void ShowAsImported()
    {
        Scene? level = m_viewport?.Scene;
        MeshComponentManager? meshes = level?.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            foreach ((EntityHandle Entity, List<MaterialRef> Materials) kept in m_keptMaterials)
            {
                ref MeshComponent component = ref meshes.Edit(kept.Entity);
                component.Materials ??= [];
                component.Materials.Clear();
                foreach (MaterialRef reference in kept.Materials)
                {
                    component.Materials.Add(reference);
                }

                component.MaterialCache = null;
            }
        }

        m_keptMaterials.Clear();
        foreach ((Diligent.Materials.Material From, Diligent.Materials.Material? Copy) made
            in m_stripped)
        {
            if (made.Copy != null)
            {
                m_retired.Add(made.Copy);
            }
        }

        m_stripped.Clear();
        m_defaultMaterial = false;
        m_withoutTextures = false;

        if ((m_options is not ModelImportOptions model) || !m_open.IsOpen)
        {
            return;
        }

        bool allMaterials = !model.ImportMaterials;
        bool allTextures = !model.ImportTextures;
        List<object> droppedMaterials = [];
        List<TextureViewHandle> droppedTextures = [];

        // Left out and found, drawn on the GPU or not (a test has no device).
        int texturesFound = 0;
        foreach (ImportPlanEntry entry in model.Selection.Entries)
        {
            if (entry.Enabled)
            {
                continue;
            }

            if (entry.Kind == ImportResourceKind.Material)
            {
                ResourceHandle? found = m_open.FindPart(entry.SourceName,
                    typeof(Diligent.Materials.Material));
                if (found?.Product != null)
                {
                    droppedMaterials.Add(found.Product);
                }
            }
            else if (entry.Kind == ImportResourceKind.Texture)
            {
                ResourceHandle? found = m_open.FindPart(entry.SourceName,
                    typeof(Diligent.Textures.Resource.Texture));
                if (found != null)
                {
                    texturesFound++;
                    if ((found.Product is Diligent.Textures.Resource.Texture texture)
                        && texture.View.IsValid)
                    {
                        droppedTextures.Add(texture.View);
                    }
                }
            }
        }

        if (!allMaterials && !allTextures && (droppedMaterials.Count == 0)
            && (texturesFound == 0))
        {
            return;
        }

        if ((meshes == null) || (level == null) || !level.IsValid(m_instance.Root))
        {
            // No view (a test): what it would draw.
            m_defaultMaterial = allMaterials || (droppedMaterials.Count != 0);
            m_withoutTextures = !m_defaultMaterial && (allTextures || (texturesFound > 0));
            return;
        }

        // As the renderer draws a mesh with none.
        m_fallbackMaterial ??= Diligent.Materials.MaterialPresets.CreatePbr("preview.default");

        meshes.ForEachEdit((ref MeshComponent component, EntityHandle entity) =>
        {
            if (!Under(level, entity, m_instance.Root) || (component.Materials == null))
            {
                return;
            }

            List<MaterialRef> drawn = [];
            bool changed = false;
            foreach (MaterialRef slot in component.Materials)
            {
                Diligent.Materials.Material? material = slot.Get;
                if ((material != null) && (allMaterials || Holds(droppedMaterials, material)))
                {
                    MaterialRef reference = new MaterialRef(Guid.Empty);

                    // Ours, borrowed.
                    reference.SetDirect(m_fallbackMaterial);
                    drawn.Add(reference);
                    m_defaultMaterial = true;
                    changed = true;
                    continue;
                }

                if ((material != null) && (allTextures || (droppedTextures.Count != 0)))
                {
                    Diligent.Materials.Material? without = Without(material, allTextures,
                        droppedTextures);
                    if (without != null)
                    {
                        MaterialRef reference = new MaterialRef(Guid.Empty);

                        // Ours, borrowed.
                        reference.SetDirect(without);
                        drawn.Add(reference);
                        m_withoutTextures = true;
                        changed = true;
                        continue;
                    }
                }

                drawn.Add(slot);
            }

            if (!changed)
            {
                return;
            }

            m_keptMaterials.Add((entity, [.. component.Materials]));
            component.Materials.Clear();
            foreach (MaterialRef reference in drawn)
            {
                component.Materials.Add(reference);
            }

            component.MaterialCache = null;
        });
    }

    /// `material` without the textures the import leaves out (every one when `all`), as a copy made
    /// once per change; null when it uses none of them.
    private Diligent.Materials.Material? Without(Diligent.Materials.Material material, bool all,
        List<TextureViewHandle> dropped)
    {
        foreach ((Diligent.Materials.Material From, Diligent.Materials.Material? Copy) made
            in m_stripped)
        {
            if (ReferenceEquals(made.From, material))
            {
                return made.Copy;
            }
        }

        Diligent.Materials.Material? copy = null;
        for (int i = 0; i < material.PropertyCount; i++)
        {
            Diligent.Materials.MaterialPropertyDef property = material.GetProperty(i);
            TextureViewHandle texture = property.IsTexture
                ? material.GetDefaultTexture(i)
                : TextureViewHandle.Invalid;
            if (!texture.IsValid)
            {
                continue;
            }

            bool drop = all;
            foreach (TextureViewHandle each in dropped)
            {
                drop = drop || (each == texture);
            }

            if (!drop)
            {
                continue;
            }

            copy ??= material.Clone();

            // Drawn with the renderer's plain fallback.
            copy.SetDefaultTexture(property.Name, TextureViewHandle.Invalid);
        }

        m_stripped.Add((material, copy));
        return copy;
    }

    /// The model as read (the importer's, or the preview's own read), or null when neither is here
    /// (the model came from the preview's cache with nothing read).
    private Models.Model? ModelAsRead => m_imported ?? m_ownRead?.Model;

    /// The picture of texture part `name` (the plan's name for it), from the model as read: its
    /// decoded pixels, or the file beside the model it names. False when there is none to show.
    private bool ShowTexture(string name)
    {
        Models.Model? model = ModelAsRead;
        if (model == null)
        {
            return false;
        }

        ReadOnlySpan<ModelTexture> textures = model.Textures;
        for (int i = 0; i < textures.Length; i++)
        {
            ModelTexture texture = textures[i];
            if (ImportedNames.ForTexture(texture, i) != name)
            {
                continue;
            }

            ImageData? pixels = null;
            if (texture.HasEmbeddedData && (texture.Width > 0) && (texture.Height > 0)
                && (texture.DataSize == ((int)texture.Width * (int)texture.Height * 4)))
            {
                // A copy.
                pixels = new ImageData((uint)texture.Width, (uint)texture.Height,
                    Imaging.PixelFormat.RGBA8, texture.Data);
            }
            else if (texture.SourceFile.Length != 0)
            {
                ImageData source = new ImageData();
                if (ImageIO.LoadImage(texture.SourceFile, source).IsError
                    || (source.Width == 0))
                {
                    return false;
                }

                pixels = (source.Format == Imaging.PixelFormat.RGBA8)
                    ? source
                    : source.ConvertFormat(Imaging.PixelFormat.RGBA8);
            }
            else
            {
                return false;
            }

            if (m_pictureView == null)
            {
                m_pictureView = ImageFilePreview.BuildImageView();
                m_picture = new ImagePreview(m_pictureView);
                _ = m_root.AddChild(m_pictureView);
            }

            // It takes them.
            m_picture!.Show(pixels);
            ShowPicture(true);
            return true;
        }

        return false;
    }

    /// The model's view, or a texture's picture in its place.
    private void ShowPicture(bool shown)
    {
        if (m_pictureView != null)
        {
            m_pictureView.Displayed = shown;
        }

        m_bar.Displayed = !shown;
        m_stage.Displayed = !shown;
    }

    /// Undoes what showing a part changed: every mesh drawn, the sphere gone, the bones as they
    /// were, the model's view in place of a picture.
    private void ShowWholeModel()
    {
        ShowPicture(false);

        Scene? level = m_viewport?.Scene;
        if (level != null)
        {
            MeshComponentManager? meshes = level.GetSystem<MeshComponentManager>();
            if ((meshes != null) && level.IsValid(m_instance.Root))
            {
                meshes.ForEachEdit((ref MeshComponent component, EntityHandle entity) =>
                {
                    if (Under(level, entity, m_instance.Root))
                    {
                        component.Visible = true;
                    }
                });
            }

            if (level.IsValid(m_sphere))
            {
                level.DestroyEntity(m_sphere);
            }
        }

        m_sphere = EntityHandle.Invalid;
        if (m_bonesByPart)
        {
            m_skeleton.Checked = false;
        }

        m_bonesByPart = false;
    }

    /// Draws only the model's meshes `keep` says to.
    private void ShowMeshes(Func<Diligent.Geometry.StaticMesh?, bool> keep)
    {
        Scene? level = m_viewport?.Scene;
        MeshComponentManager? meshes = level?.GetSystem<MeshComponentManager>();
        if ((meshes == null) || (level == null) || !level.IsValid(m_instance.Root))
        {
            return;
        }

        meshes.ForEachEdit((ref MeshComponent component, EntityHandle entity) =>
        {
            if (Under(level, entity, m_instance.Root))
            {
                component.Visible = keep(component.Mesh.Get);
            }
        });
    }

    /// Shows the part asked for in place of the whole model, as far as the bound model has it.
    private void ApplyPart()
    {
        ShowWholeModel();
        if (!m_open.IsOpen)
        {
            return;
        }

        Scene? level = m_viewport?.Scene;
        switch (m_partKind)
        {
            case ImportResourceKind.Mesh:
                ApplyMeshPart();
                break;

            case ImportResourceKind.Material:
                ApplyMaterialPart(level);
                break;

            case ImportResourceKind.Skeleton:
                if ((m_instance.Skinned.Count != 0) && !m_skeleton.Checked)
                {
                    m_skeleton.Checked = true;
                    m_bonesByPart = true;
                }

                break;

            case ImportResourceKind.Texture:
                _ = ShowTexture(m_partName);
                break;

            case ImportResourceKind.AnimationClip:
                ApplyClipPart();
                break;

            default:
                break;
        }
    }

    private void ApplyMeshPart()
    {
        ResourceHandle? found = m_open.FindPart(m_partName,
            typeof(Diligent.Geometry.StaticMesh));
        if (found == null)
        {
            return;
        }

        object? mesh = found.Product;
        ShowMeshes(drawn => ReferenceEquals(drawn, mesh));

        // Still, as it is.
        m_playback?.SetPlaying(false);
        ShowPlay();
    }

    private void ApplyMaterialPart(Scene? level)
    {
        ResourceHandle? found = m_open.FindPart(m_partName,
            typeof(Diligent.Materials.Material));
        MeshComponentManager? meshes = level?.GetSystem<MeshComponentManager>();
        if ((found?.Product is not Diligent.Materials.Material material) || (meshes == null)
            || (level == null))
        {
            return;
        }

        ShowMeshes(drawn => false);
        m_sphereMesh ??= Diligent.Geometry.Primitives.Sphere(0.5f, 48, 24);
        m_sphere = level.CreateEntity("material.sphere");

        Transform at = new Transform
        {
            Position = m_center,

            // About the model's size, so the framing holds.
            Scale = new Float3(m_radius * 1.2f, m_radius * 1.2f, m_radius * 1.2f),
        };

        level.SetLocalTransform(m_sphere, at);

        ref MeshComponent drawnComponent = ref meshes.Add(m_sphere);

        // Runtime built, not an asset.
        drawnComponent.Mesh.SetDirect(m_sphereMesh);

        // The cache's, borrowed.
        drawnComponent.SetMaterial(material);
    }

    private void ApplyClipPart()
    {
        for (int a = 0; a < m_clipNames.Count; a++)
        {
            if (ImportedNames.ForAsset(m_clipNames[a], "anim", a) != m_partName)
            {
                continue;
            }

            if (m_playback != null)
            {
                m_playback.Select(a);
                m_playback.SetPlaying(true);
            }

            m_clips.SelectedIndex = a;
            ShowPlay();
            break;
        }
    }

    /// What the worker reads, for the main thread to cook and bind: nothing else touches it until it
    /// is back.
    private sealed class Read
    {
        public Models.Model Model { get; } = new Models.Model();

        /// Handed to OpenModel.Bind, which takes it.
        public ModelStats? Stats { get; set; } = new ModelStats();

        /// What the cook made, to bind.
        public Guid Guid { get; set; }

        public ModelOpenOutcome Outcome { get; set; } = ModelOpenOutcome.NotFound;
    }
}

/// Previews the model files an importer lists by one asset type, cooking each into a folder under
/// the open project's cache.
public sealed class ModelFilePreviewFactory : IImportPreviewFactory
{
    private readonly Type m_type;

    /// BORROWED: the editor's (or a test's), which outlive it.
    private readonly EditorContext m_context;
    private readonly AssetPageServicesSource? m_services;

    public ModelFilePreviewFactory(Type type, EditorContext context,
        AssetPageServicesSource? services)
    {
        m_type = type;
        m_context = context;
        m_services = services;
    }

    public Type AssetType => m_type;

    /// Registers the model preview for the files the model importer lists (its manifests).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.ImportPreviews.Register(new ModelFilePreviewFactory(
            typeof(ModelManifestAsset), context, services));
    }

    public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks)
    {
        if (m_context.Project == null)
        {
            return null;
        }

        string projectCache = m_context.Project.CacheRoot();
        string cacheRoot = Path.Join(projectCache, ModelFilePreview.CacheFolder);
        FileSystem.CreateDirectory(projectCache);
        FileSystem.CreateDirectory(cacheRoot);

        AssetPageServices services = (m_services != null)
            ? m_services.Make()
            : new AssetPageServices();
        return new ModelFilePreview(file.Path, cacheRoot, tasks, services,
            (file.Prepared as LoadedModel)?.Model, file.Options);
    }
}
