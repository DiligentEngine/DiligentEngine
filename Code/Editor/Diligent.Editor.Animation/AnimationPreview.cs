using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.GUI;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Animation;

// What the animation pages' previews share: a skeleton drawn as its bones (a line from each to its
// parent, a cross at each joint, one bone drawn apart from the rest when chosen), the path a clip's
// root motion travels drawn on the ground, and the rig a pose is shown on (AnimationPreviewRig):
// the skeleton and the skinned mesh the preview plays on, picked on the preview's bar, each
// optional (no mesh: the bones alone), the mesh skinned with the pose each frame. Bones and Mesh on
// the bar hide either, the mesh's pick kept.

/// Poses the preview's mesh with the rig's matrices, as an animator poses a game's: drawing asks it
/// for the palette (ISkinningPaletteSource).
public sealed class AnimationPreviewPose : SceneSystem, ISkinningPaletteSource
{
    public EntityHandle Mesh = EntityHandle.Invalid;

    /// The rig's, for the frame; null: the bind pose. THE CALLER'S array, where the Beef held a
    /// pointer into it; a palette is a ReadOnlyMemory here, which an array can give and a span
    /// cannot.
    public Float4x4[]? Matrices;

    public int Count;

    public override ISkinningPaletteSource AsSkinningPaletteSource => this;

    /// It poses one mesh, while it has the rig's matrices: the version is which, and whether.
    public ulong PosedVersion => ((ulong)Mesh.Index << 33) ^ ((ulong)Mesh.Generation << 1)
        ^ (((Matrices != null) && (Count != 0)) ? 1UL : 0UL);

    public bool SkinningPaletteOf(EntityHandle mesh, out SkinningPalette outPalette)
    {
        outPalette = default;
        if ((mesh != Mesh) || (Matrices == null) || (Count == 0))
        {
            return false;
        }

        outPalette.Current = new ReadOnlyMemory<Float4x4>(Matrices, 0, Count);
        return true;
    }
}

public static class AnimationPreview
{
    /// `skeleton` in the pose `localPoses` as its bones, placed by `placement`; `chosen` (-1: none)
    /// drawn apart, over everything. `worldScratch` is the caller's, kept between frames; it holds
    /// every bone's world matrix after. `overTheModel` draws every bone over everything (bones
    /// inside a mesh).
    public static void DrawSkeletonBones(DebugDraw draw, Skeleton skeleton,
        ReadOnlySpan<BoneTransform> localPoses, List<Float4x4> worldScratch, Float4x4 placement,
        int chosen = -1, bool overTheModel = false)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(worldScratch);

        int boneCount = skeleton.BoneCount;
        if ((boneCount == 0) || (localPoses.Length < boneCount))
        {
            return;
        }

        Resize(worldScratch, boneCount);

        Span<Float4x4> world = CollectionsMarshal.AsSpan(worldScratch);
        skeleton.ComputeWorldPoses(localPoses, world);
        for (int b = 0; b < boneCount; b++)
        {
            world[b] = world[b] * placement;
        }

        Color boneColor = new Color(0.35f, 0.85f, 1.0f, 1.0f);
        Color chosenColor = new Color(1.0f, 0.78f, 0.25f, 1.0f);
        for (int b = 0; b < boneCount; b++)
        {
            Bone? bone = skeleton.GetBone(b);
            bool isChosen = b == chosen;
            Color color = isChosen ? chosenColor : boneColor;
            Float3 joint = JointPosition(world[b]);
            if ((bone != null) && (bone.ParentIndex >= 0) && (bone.ParentIndex < boneCount))
            {
                draw.DrawLine(JointPosition(world[bone.ParentIndex]), joint, color,
                    isChosen || overTheModel);
            }

            draw.DrawCross(joint, isChosen ? 0.05f : 0.02f, color);
        }
    }

    /// Fills `model` with `skeleton`'s bones, each under its parent in the skeleton's order among
    /// its siblings, a bone icon each; `rows` gets the bone each node is, by node (a TreeView's
    /// item id). With `search`, only the bones whose names hold it (any case) and every bone above
    /// one, so its place in the hierarchy shows. For the skeleton page and the import window.
    public static void FillBoneTree(TreeModel model, List<int> rows, Skeleton skeleton,
        string search = "")
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(skeleton);

        model.Clear();
        rows.Clear();

        int count = skeleton.BoneCount;
        bool[] kept = new bool[count];
        bool all = string.IsNullOrEmpty(search);
        for (int b = 0; b < count; b++)
        {
            kept[b] = all;
        }

        if (!all)
        {
            for (int b = 0; b < count; b++)
            {
                if (!NameOf(skeleton, b).Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                for (int walk = b; (walk >= 0) && (walk < count) && !kept[walk];
                    walk = ParentOf(skeleton, walk))
                {
                    kept[walk] = true;
                }
            }
        }

        for (int b = 0; b < count; b++)
        {
            int parent = ParentOf(skeleton, b);
            if (((parent < 0) || (parent >= count)) && kept[b])
            {
                AddBoneNode(model, rows, skeleton, kept, b, TreeModel.Root);
            }
        }
    }

    public static Float3 JointPosition(in Float4x4 world) =>
        new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);

    /// The path `clip`'s root motion travels from its start (on the ground, and up where it takes
    /// its height), and where the clip is along it at `time`. Nothing for a clip without one.
    public static void DrawRootMotionPath(DebugDraw draw, AnimationClip clip, float time)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ArgumentNullException.ThrowIfNull(clip);

        RootMotionCurve curve = clip.RootMotion;
        if (curve.IsEmpty)
        {
            return;
        }

        Color path = new Color(1.0f, 0.75f, 0.2f, 1.0f);
        Float3 start = curve.Positions[0];

        Float3 OnGround(Float3 p) => new Float3(curve.Horizontal ? (p.X - start.X) : 0.0f,
            curve.Vertical ? (p.Y - start.Y) : 0.0f, curve.Horizontal ? (p.Z - start.Z) : 0.0f);

        for (int i = 0; (i + 1) < curve.Positions.Count; i++)
        {
            draw.DrawLine(OnGround(curve.Positions[i]), OnGround(curve.Positions[i + 1]), path,
                true);
        }

        RootMotionDelta now = RootMotion.ClipRootMotion(clip, 0.0f, time, false);
        draw.DrawWireSphere(now.Translation, 0.04f, path, 10, true);
    }

    /// `pane`'s camera put where the bones at `world` (their model-space matrices, as
    /// DrawSkeletonBones leaves them) fill the view: a skeleton may be a few centimetres tall or a
    /// hundred metres. False without a preview or bones.
    public static bool FrameBones(PreviewPane? pane, ReadOnlySpan<Float4x4> world)
    {
        PreviewViewport? preview = pane?.Viewport;
        if ((preview == null) || world.IsEmpty)
        {
            return false;
        }

        Float3 low = JointPosition(world[0]);
        Float3 high = low;
        foreach (Float4x4 bone in world)
        {
            Float3 at = JointPosition(bone);
            low = new Float3(System.Math.Min(low.X, at.X), System.Math.Min(low.Y, at.Y),
                System.Math.Min(low.Z, at.Z));
            high = new Float3(System.Math.Max(high.X, at.X), System.Math.Max(high.Y, at.Y),
                System.Math.Max(high.Z, at.Z));
        }

        // From the front and a little above, far enough that the tallest side fills about two
        // thirds.
        Float3 middle = (low + high) * 0.5f;
        float size = System.Math.Max(
            System.Math.Max(high.X - low.X, high.Y - low.Y),
            System.Math.Max(high.Z - low.Z, 0.01f));
        float distance = size * 1.6f;

        Camera.EditorCamera camera = preview.Camera;
        camera.Position = middle + (Normalized(new Float3(0.35f, 0.3f, 1.0f)) * distance);
        camera.LookAt(middle);
        camera.NearZ = System.Math.Min(camera.NearZ, distance * 0.05f);
        camera.FarZ = System.Math.Max(camera.FarZ, distance * 4.0f);
        return true;
    }

    /// Where the rig stands at `time` when it travels by `clip`'s root motion from its start.
    public static Float4x4 RootMotionPlacement(AnimationClip clip, float time)
    {
        ArgumentNullException.ThrowIfNull(clip);

        if (clip.RootMotion.IsEmpty)
        {
            return Float4x4.Identity();
        }

        RootMotionDelta moved = RootMotion.ClipRootMotion(clip, 0.0f, time, false);
        return new Transform(moved.Translation,
            Quaternion.FromAxisAngle(new Float3(0, 1, 0), moved.Yaw),
            new Float3(1, 1, 1)).ToMatrix();
    }

    /// Bone `bone` under node `parentNode`, then the bones kept under it.
    private static void AddBoneNode(TreeModel model, List<int> rows, Skeleton skeleton,
        bool[] kept, int bone, int parentNode)
    {
        string name = NameOf(skeleton, bone);
        string label = (name.Length != 0) ? name : $"Bone {bone}";
        int node = model.AddNode(parentNode, label);
        model.SetIcon(node, "Editor/Icons/Types/SkeletonAsset.svg", "cat-animation");
        rows.Add(bone);
        for (int child = 0; child < skeleton.BoneCount; child++)
        {
            if ((ParentOf(skeleton, child) == bone) && kept[child])
            {
                AddBoneNode(model, rows, skeleton, kept, child, node);
            }
        }
    }

    private static string NameOf(Skeleton skeleton, int bone) =>
        skeleton.GetBone(bone)?.Name ?? string.Empty;

    private static int ParentOf(Skeleton skeleton, int bone) =>
        skeleton.GetBone(bone)?.ParentIndex ?? -1;

    /// `list` exactly `count` long, as the Beef's Count setter was.
    private static void Resize(List<Float4x4> list, int count)
    {
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < count)
        {
            list.Add(Float4x4.Identity());
        }
    }
}

/// The skeleton and the skinned mesh a preview shows a pose on, picked on its bar.
public sealed class AnimationPreviewRig
{
    /// Borrowed: the page's, which outlive the rig.
    private readonly EditorContext m_context;
    private readonly AssetPageServices m_services;
    private readonly PreviewPane m_pane;
    private readonly AssetPickerSlot? m_skeletonSlot;
    private readonly AssetPickerSlot? m_meshSlot;
    private readonly List<BoneTransform> m_bind = [];
    private readonly List<Float4x4> m_world = [];
    private readonly List<Float4x4> m_skinning = [];

    /// Where hidden bones are placed, never drawn.
    private readonly DebugDraw m_unshown = new DebugDraw();

    // The bar's Bones and Mesh (the tree owns the controls it is given).
    private readonly ToolButton? m_bonesButton;
    private readonly ToolButton? m_meshButton;

    private Guid m_skeletonId;
    private Guid m_meshId;
    private Proxy<Skeleton> m_skeleton;
    private Proxy<StaticMesh> m_mesh;

    /// The product the entity draws, as last pointed.
    private StaticMesh? m_shownMesh;
    private EntityHandle m_meshEntity = EntityHandle.Invalid;

    /// The skeleton the first frame was told for.
    private Skeleton? m_framedFor;
    private System.Action? m_onPicked;
    private System.Action? m_onFirstShown;
    private bool m_bonesShown = true;
    private bool m_meshShown = true;

    /// Over `pane`'s preview (its scene given a sun and the mesh's entity), its two slots placed
    /// among the preview's own choices. Without a preview (a test), it still keeps what was picked.
    public AnimationPreviewRig(EditorContext context, AssetPageServices services, PreviewPane pane)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(pane);

        m_context = context;
        m_services = services;
        m_pane = pane;

        // The slots: what makes a skeleton, asked of the builders; a skinned mesh's asset, by its
        // type.
        m_skeletonSlot = MakeSlot("preview-skeleton",
            "The skeleton the preview plays on; kept for this asset", true);
        m_skeletonSlot.AcceptTypesOf(services.Refs, typeof(Skeleton));
        m_meshSlot = MakeSlot("preview-mesh",
            "The skinned mesh drawn over the skeleton (none: the bones alone); kept for this asset",
            false);
        m_meshSlot.SetAcceptedTypes(["SkinnedMeshAsset"]);
        Labelled("Skeleton", m_skeletonSlot);
        Labelled("Mesh", m_meshSlot);

        // What shows of it: the bones, the mesh (hidden, its pick kept), each this page's alone.
        m_bonesButton = Toggle("preview-bones", "Bones",
            "Draw the skeleton's bones over the preview", SetBonesShown);
        m_meshButton = Toggle("preview-mesh-shown", "Mesh",
            "Draw the skinned mesh (off: hidden, its pick kept)", SetMeshShown);

        Scene? scene = pane.Viewport?.Scene;
        if (scene == null)
        {
            return;
        }

        // A sun so a skinned mesh is lit (the bones need none), and the mesh's entity, drawing
        // nothing until one is picked.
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

        m_meshEntity = scene.CreateEntity("PreviewMesh");

        MeshComponentManager? components = scene.GetSystem<MeshComponentManager>();
        if (components != null)
        {
            _ = components.Add(m_meshEntity);
        }

        scene.AddSystem<AnimationPreviewPose>().Mesh = m_meshEntity;
        pane.Viewport!.Camera.Position = new Float3(0.0f, 1.4f, 3.2f);
        pane.Viewport.Camera.LookAt(new Float3(0.0f, 0.9f, 0.0f));
    }

    public Guid SkeletonId => m_skeletonId;

    public Guid MeshId => m_meshId;

    /// The cooked skeleton (null: none picked, or not cooked yet).
    public Skeleton? CookedSkeleton => m_skeleton.Get;

    // === For tests ===

    public AssetPickerSlot? SkeletonSlot => m_skeletonSlot;

    public AssetPickerSlot? MeshSlot => m_meshSlot;

    public ToolButton? BonesButton => m_bonesButton;

    public ToolButton? MeshButton => m_meshButton;

    /// Whether its bones are drawn, and its mesh (hidden, its pick kept): the bar's Bones and Mesh,
    /// the page's alone.
    public bool BonesShown => m_bonesShown;

    public bool MeshShown => m_meshShown;

    /// The skeleton it plays on (empty: none) and the skinned mesh drawn over it (empty: the bones
    /// alone), each bound by its asset's id.
    public void SetSkeleton(Guid id)
    {
        m_skeletonId = id;
        m_skeleton.Forget();
        m_skeleton = default;
        if ((m_context.Resources != null) && (id != Guid.Empty))
        {
            m_skeleton = m_context.Resources.Bind<Skeleton>(id);
            m_skeleton.Retain();
        }

        ShowSlot(m_skeletonSlot, id);
    }

    public void SetMesh(Guid id)
    {
        m_meshId = id;
        m_mesh.Forget();
        m_mesh = default;
        if ((m_context.Resources != null) && (id != Guid.Empty))
        {
            m_mesh = m_context.Resources.Bind<StaticMesh>(id);
            m_mesh.Retain();
        }

        // Pointed at the product once it resolves (Show).
        PointMeshAt(null);
        ShowSlot(m_meshSlot, id);
    }

    /// Told when the user picks either: the page keeps them with the project.
    public void SetOnPicked(System.Action? picked) => m_onPicked = picked;

    /// Told once, the first time a skeleton shows (the page frames it).
    public void SetOnFirstShown(System.Action? shown) => m_onFirstShown = shown;

    /// Once a frame: `pose` (the skeleton's local poses; empty or short: its bind pose) shown,
    /// placed by `placement`, its bones drawn (`chosen` apart) and the mesh skinned with it.
    public void Show(ReadOnlySpan<BoneTransform> pose, Float4x4 placement, int chosen = -1)
    {
        PreviewViewport? preview = m_pane.Viewport;
        if ((preview == null) || !preview.IsValid)
        {
            return;
        }

        DebugDraw draw = preview.SceneDebugDraw;
        draw.DrawGrid(new Float3(0.0f, 0.0f, 0.0f), 4.0f, 8, new Color(0.25f, 0.25f, 0.28f, 1.0f));

        // The mesh follows its product (a cook or a reload makes a new one).
        StaticMesh? mesh = m_mesh.Get;
        if (!ReferenceEquals(mesh, m_shownMesh))
        {
            PointMeshAt(mesh);
        }

        Skeleton? skeleton = CookedSkeleton;
        if ((skeleton == null) || (skeleton.BoneCount <= 0))
        {
            return;
        }

        int boneCount = skeleton.BoneCount;
        if (pose.Length < boneCount)
        {
            BindPose(skeleton, boneCount);
            pose = CollectionsMarshal.AsSpan(m_bind);
        }

        // Hidden bones are still placed (the framing and the mesh read them), drawn where nothing
        // shows.
        if (m_bonesShown)
        {
            AnimationPreview.DrawSkeletonBones(draw, skeleton, pose, m_world, placement, chosen);
        }
        else
        {
            m_unshown.Clear();
            AnimationPreview.DrawSkeletonBones(m_unshown, skeleton, pose, m_world, placement,
                chosen);
        }

        if (!ReferenceEquals(skeleton, m_framedFor) && (m_world.Count != 0))
        {
            m_framedFor = skeleton;
            m_onFirstShown?.Invoke();
        }

        MeshComponentManager? components = MeshComponentsOf();
        if ((components == null) || !m_meshEntity.IsAssigned || (mesh == null))
        {
            return;
        }

        components.Edit(m_meshEntity).Visible = m_meshShown;

        // Skinned with the pose, placed where the bones are.
        while (m_skinning.Count < boneCount)
        {
            m_skinning.Add(Float4x4.Identity());
        }

        skeleton.ComputeSkinningMatrices(pose,
            CollectionsMarshal.AsSpan(m_skinning)[..boneCount]);

        AnimationPreviewPose? posing = PoseOf();
        if (posing != null)
        {
            // The system reads the array itself, where the Beef handed it a pointer into the list.
            posing.Matrices = [.. m_skinning];
            posing.Count = boneCount;
        }

        Transform placed = new Transform
        {
            Position = new Float3(placement.M[3][0], placement.M[3][1], placement.M[3][2]),
            Rotation = QuaternionFromRotationMatrix(placement),
        };

        preview.Scene!.SetLocalTransform(m_meshEntity, placed);
    }

    /// The preview's camera put where the bones last shown fill the view (a skeleton may be a few
    /// centimetres tall or a hundred metres); false when none have shown yet.
    public bool Frame() =>
        AnimationPreview.FrameBones(m_pane, CollectionsMarshal.AsSpan(m_world));

    public void SetBonesShown(bool shown)
    {
        m_bonesShown = shown;
        if ((m_bonesButton != null) && (m_bonesButton.Checked != shown))
        {
            m_bonesButton.Checked = shown;
        }
    }

    public void SetMeshShown(bool shown)
    {
        m_meshShown = shown;
        if ((m_meshButton != null) && (m_meshButton.Checked != shown))
        {
            m_meshButton.Checked = shown;
        }

        MeshComponentManager? components = MeshComponentsOf();
        if ((components != null) && m_meshEntity.IsAssigned)
        {
            components.Edit(m_meshEntity).Visible = shown;
        }
    }

    /// The entity lets go of the pose's matrices, and the rig of its two bindings.
    public void Close()
    {
        PointMeshAt(null);
        m_skeleton.Forget();
        m_skeleton = default;
        m_mesh.Forget();
        m_mesh = default;
    }

    /// `skeleton`'s bind pose in m_bind, as the pose shown when none is given.
    private void BindPose(Skeleton skeleton, int boneCount)
    {
        while (m_bind.Count > boneCount)
        {
            m_bind.RemoveAt(m_bind.Count - 1);
        }

        while (m_bind.Count < boneCount)
        {
            m_bind.Add(new BoneTransform());
        }

        Span<BoneTransform> bind = CollectionsMarshal.AsSpan(m_bind);
        for (int b = 0; b < boneCount; b++)
        {
            Bone? bone = skeleton.GetBone(b);
            bind[b] = (bone != null) ? bone.LocalBindPose : new BoneTransform();
        }
    }

    // A toggle on the preview's bar, on.
    private ToolButton Toggle(string id, string text, string tooltip, System.Action<bool> set)
    {
        ToolButton button = new ToolButton
        {
            Id = id,
            IsToggle = true,
            Checked = true,
            Text = text,
            ShowsText = true,
            Tooltip = tooltip,
        };

        button.SetOnToggled(set);
        m_pane.AddControl(button);
        return button;
    }

    private void Labelled(string text, AssetPickerSlot slot)
    {
        GUI.Label label = new GUI.Label
        {
            Text = text,
        };

        label.AddClass("preview-hint");
        m_pane.AddControl(label);
        m_pane.AddControl(slot);
    }

    private AssetPickerSlot MakeSlot(string id, string tooltip, bool skeleton)
    {
        AssetPickerSlot slot = new AssetPickerSlot
        {
            Id = id,
            Tooltip = tooltip,
        };

        slot.AddClass("preview-slot");

        ResourceRefServices? refs = m_services.Refs;
        if (refs?.Pick != null)
        {
            slot.SetOnPick(() => refs.Pick(slot.AcceptedTypes,
                skeleton ? m_skeletonId : m_meshId, picked => Assign(skeleton, picked)));
        }

        slot.SetOnClear(() => Assign(skeleton, Guid.Empty));
        slot.SetOnDropped(dropped => Assign(skeleton, dropped));
        return slot;
    }

    private void Assign(bool skeleton, Guid id)
    {
        if (skeleton)
        {
            SetSkeleton(id);
        }
        else
        {
            SetMesh(id);
        }

        m_onPicked?.Invoke();
    }

    private void ShowSlot(AssetPickerSlot? slot, Guid id)
    {
        if (slot == null)
        {
            return;
        }

        ResourceRefServices? refs = m_services.Refs;
        if ((id != Guid.Empty) && (refs?.Describe != null))
        {
            ResourceRefShown shown = new ResourceRefShown();
            if (refs.Describe(id, shown))
            {
                slot.SetValue(shown.Name);
                slot.SetGlyph(shown.Glyph, shown.GlyphClass);
                return;
            }
        }

        slot.SetValue(string.Empty);
        slot.SetGlyph(string.Empty);
    }

    private MeshComponentManager? MeshComponentsOf() =>
        m_pane.Viewport?.Scene?.GetSystem<MeshComponentManager>();

    // What poses the preview's mesh, found through the scene (it owns it), or null.
    private AnimationPreviewPose? PoseOf() =>
        m_pane.Viewport?.Scene?.GetSystem<AnimationPreviewPose>();

    private void PointMeshAt(StaticMesh? mesh)
    {
        m_shownMesh = mesh;

        AnimationPreviewPose? posing = PoseOf();
        if (posing != null)
        {
            // Until the next pose is shown.
            posing.Matrices = null;
            posing.Count = 0;
        }

        MeshComponentManager? components = MeshComponentsOf();
        if ((components == null) || !m_meshEntity.IsAssigned)
        {
            return;
        }

        ref MeshComponent component = ref components.Edit(m_meshEntity);
        component.Mesh.SetId(Guid.Empty);

        // The product the proxy resolved: the proxy keeps it bound.
        component.Mesh.SetDirect(mesh);
    }
}
