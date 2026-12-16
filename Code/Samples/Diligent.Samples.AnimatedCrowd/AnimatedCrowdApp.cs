using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Imgui;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.AnimatedCrowd;

/// A crowd drawn as INSTANCED SETS rather than entities: one instanced mesh per clip group, and
/// one shared pose pool animating all of it.
///
/// That is the whole difference from the per character stress test. The cost is the number of
/// clips times the number of poses, per frame, and does not grow with the crowd. Where
/// AnimStressTest measures what a thousand players cost, this measures what replacing them with
/// thirty two shared palettes buys.
public sealed class AnimatedCrowdApp : DefaultApplication
{
    private const int BatchSize = 500;
    private const float CharacterSpacing = 8.0f;
    private const float CharacterSize = 6.0f;
    private const float FloorY = -7.0f;
    private const float FloorBaseSize = 120.0f;

    /// The phase buckets in one shared pose pool.
    private const uint PoseCount = 32;

    /// The cap on how many distinct clips the crowd mixes across.
    private const int MaxClipGroups = 6;
    private const string OutputDir = "Output/AnimatedCrowd";
    private const string ModelFile = "Samples/Models/QuaterniusCharacter/glTF/Character.gltf";

    /// One colour per clip group, so a glance says which clip a character is playing.
    private static readonly Float3[] ClipColors =
    [
        new Float3(1.00f, 0.45f, 0.40f), new Float3(0.45f, 0.90f, 0.50f),
        new Float3(0.45f, 0.65f, 1.00f), new Float3(1.00f, 0.85f, 0.35f),
        new Float3(0.90f, 0.50f, 1.00f), new Float3(0.45f, 0.95f, 0.95f),
    ];

    private static readonly string[] PolicyNames =
        ["Random (hashed)", "Wave (diagonal)", "Columns", "Clusters", "Custom (rings)"];

    private readonly CookedModel m_model = new CookedModel();
    private readonly List<SkinnedPart> m_skinnedParts = [];
    private readonly List<EntityHandle> m_crowdParts = [];

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_floor = EntityHandle.Invalid;
    private EntityHandle m_keyLight = EntityHandle.Invalid;

    private StaticMesh? m_floorMesh;
    private Material? m_floorMaterial;
    private SkinnedMesh? m_mergedMesh;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private int m_crowdCount;
    private int m_clipGroups = 1;
    private bool m_tintEnabled = true;
    private bool m_mergeMeshes;
    private bool m_singleClip;
    private PosePolicy m_posePolicy = PosePolicy.Random;

    private Diligent.Core.Random m_random = new Diligent.Core.Random(0x9E3779B97F4A7C15UL);
    private FlyCamera m_fly = new FlyCamera();
    private float m_frameTimeMs = 16.6f;
    private bool m_showHud = true;

    public override RenderWindowDesc MainRenderWindow
    {
        get
        {
            RenderWindowDesc desc = RenderWindowDesc.Create();
            desc.PresentMode = PresentMode.Immediate;
            return desc;
        }
    }

    public override void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.Configure(host);

        // Dear ImGui is a plugin: this process's host enables it, and it adds its own subsystem
        // from what the app offers (its graphics device and data mount).
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["imgui"], new PluginLoadReport());
        }

        m_overlay = host.Subsystems.GetSubsystem<ImguiSubsystem>();
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        m_scene = PrimaryScenes.CreateScene("crowd");
        m_fly.Position = new Float3(0.0f, 10.0f, 26.0f);
        m_fly.Pitch = -0.25f;

        EnvironmentSystem? environment = m_scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            environment.Environment.AmbientColor = new Color(0.12f, 0.16f, 0.28f, 1.0f);
            environment.Environment.AmbientIntensity = 0.35f;
        }

        m_camera = m_scene.CreateEntity("camera");
        m_scene.SetLocalPosition(m_camera, new Float3(0.0f, 14.0f, 30.0f));
        {
            Transform transform = m_scene.GetLocalTransform(m_camera);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.48f);
            m_scene.SetLocalTransform(m_camera, transform);
        }

        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            cameras.Add(m_camera).ClearColor = new Color(0.02f, 0.02f, 0.03f, 1.0f);
        }

        MeshComponentManager? meshes = m_scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            m_floor = m_scene.CreateEntity("floor");
            m_scene.SetLocalPosition(m_floor, new Float3(0.0f, FloorY, 0.0f));

            m_floorMesh = Primitives.Plane(FloorBaseSize, FloorBaseSize);
            m_floorMaterial = MaterialPresets.CreatePbr("lit",
                new Float4(0.5f, 0.5f, 0.53f, 1.0f), 0.0f, 0.65f);

            ref MeshComponent mesh = ref meshes.Add(m_floor);
            mesh.Mesh.SetDirect(m_floorMesh);
            mesh.SetMaterial(m_floorMaterial);
        }

        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            m_keyLight = m_scene.CreateEntity("keyLight");
            Transform transform = m_scene.GetLocalTransform(m_keyLight);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.9f)
                * Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 0.5f);
            m_scene.SetLocalTransform(m_keyLight, transform);

            ref LightComponent light = ref lights.Add(m_keyLight);
            light.Type = LightType.Directional;
            light.Color = new Color(1.0f, 0.97f, 0.92f, 1.0f);
            light.Intensity = 2.5f;
            light.CastsShadows = true;
        }

        LoadModel(host);

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render != null)
        {
            render.Exposure = 0.5f;
        }

        Console.WriteLine(
            "AnimatedCrowd: Space adds a batch, Backspace removes one, K toggles");
        Console.WriteLine("shadows, H hides the panel, Esc exits.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        IInputManager? input = host.Shell?.Input;
        if (m_overlay != null)
        {
            m_overlay.NewFrame(input, deltaTime);
            BuildHud(host.Subsystems.GetSubsystem<RenderSubsystem>());
        }

        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
            if (!HandleKeys(host, input.Keyboard))
            {
                return;
            }
        }

        if (m_scene == null)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);

        m_frameTimeMs = (m_frameTimeMs * 0.9f) + (deltaTime * 1000.0f * 0.1f);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if ((m_scene != null) && (frame.Height > 0))
        {
            CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
            if (cameras != null)
            {
                ref CameraComponent camera = ref cameras.Edit(m_camera);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref camera))
                {
                    camera.Aspect = (float)frame.Width / frame.Height;
                }
            }
        }

        // The scene and the window overlays, the panel among them, before the screenshot copy.
        RenderFrame(host, ref frame);
        FinishFrame(host, ref frame);
    }

    public override void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        host.Graphics?.Raw?.WaitIdle();

        base.OnShutdown(host);
        m_model.Dispose();
        Console.WriteLine("AnimatedCrowd: shutting down.");
    }

    private bool HandleKeys(IApplicationHost host, IKeyboard keyboard)
    {
        if (keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
            return false;
        }

        if (keyboard.IsKeyPressed(KeyCode.Space))
        {
            RebuildToCount(m_crowdCount + BatchSize);
        }

        if (keyboard.IsKeyPressed(KeyCode.Backspace))
        {
            RebuildToCount((m_crowdCount > BatchSize) ? (m_crowdCount - BatchSize) : 0);
        }

        if (keyboard.IsKeyPressed(KeyCode.H))
        {
            m_showHud = !m_showHud;
        }

        if (keyboard.IsKeyPressed(KeyCode.K))
        {
            ToggleShadows();
        }

        if (keyboard.IsKeyPressed(KeyCode.I))
        {
            RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
            if (render != null)
            {
                render.InstanceSharing = !render.InstanceSharing;
                Console.WriteLine(render.InstanceSharing
                    ? "Instance sharing: ON"
                    : "Instance sharing: OFF (the forward pass refills)");
            }
        }

        return true;
    }

    private void ToggleShadows()
    {
        if ((m_scene == null) || !m_keyLight.IsAssigned)
        {
            return;
        }

        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        ref LightComponent light = ref lights.Edit(m_keyLight);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref light))
        {
            light.CastsShadows = !light.CastsShadows;
            Console.WriteLine(light.CastsShadows
                ? "Directional shadows: ON"
                : "Directional shadows: OFF");
        }
    }

    private void LoadModel(IApplicationHost host)
    {
        IDevice? device = host.Graphics?.Raw;
        if (!m_model.Open(DataPath(OutputDir), device))
        {
            return;
        }

        string path = DataPath(ModelFile);
        if (!FileExists(path))
        {
            Console.WriteLine(
                $"AnimatedCrowd: no model at {ModelFile}, showing an empty stage.");
            return;
        }

        if (!m_model.Cook("Char", path, CharacterSize))
        {
            return;
        }

        CollectSkinnedParts();
        if (m_skinnedParts.Count == 0)
        {
            Console.Error.WriteLine("AnimatedCrowd: no skinned mesh in the model");
            return;
        }

        RebuildToCount(BatchSize);
    }

    /// Every SKINNED mesh of the character with its material. A static part is skipped: it has
    /// no pose to share, and drawing it would need a separate path.
    private void CollectSkinnedParts()
    {
        ModelResource resource = m_model.Resource!;
        for (int i = 0; i < resource.Meshes.Count; ++i)
        {
            StaticMesh? mesh = resource.Mesh(i);
            if ((mesh == null) || !mesh.IsSkinned)
            {
                continue;
            }

            int materialIndex = (i < resource.MeshMaterial.Count)
                ? resource.MeshMaterial[i]
                : -1;
            Material? material = null;
            if ((materialIndex >= 0) && (materialIndex < m_model.Materials.Count))
            {
                material = m_model.Materials[materialIndex];
            }
            else if (m_model.Materials.Count != 0)
            {
                material = m_model.Materials[0];
            }

            SkinnedPart part = new SkinnedPart(mesh, material, materialIndex)
            {
                Slots = [],
            };

            // What its submeshes index.
            resource.MeshMaterialIndices(i, part.Slots);
            m_skinnedParts.Add(part);
        }
    }

    // ---- the crowd ----

    /// Rebuilds the whole crowd: a set per clip group, each with its subset of the transforms,
    /// and one pose pool driving them.
    private void RebuildToCount(int count)
    {
        InstancedMeshComponentManager? sets =
            m_scene!.GetSystem<InstancedMeshComponentManager>();
        InstancedSkinningComponentManager? animations =
            m_scene.GetSystem<InstancedSkinningComponentManager>();
        if ((sets == null) || (animations == null) || (m_skinnedParts.Count == 0))
        {
            return;
        }

        foreach (EntityHandle entity in m_crowdParts)
        {
            m_scene.DestroyEntity(entity);
        }

        m_crowdParts.Clear();

        int side = (count == 0) ? 1 : (int)MathF.Ceiling(MathF.Sqrt(count));
        float half = (side - 1.0f) * 0.5f;

        // A single clip collapses the herd onto ONE pose pool, which is the only way the
        // spatial pose policies read: across six clips a wave is there but overlaid on six
        // different animations, and looks like noise.
        ModelResource resource = m_model.Resource!;
        int clipCount = m_singleClip
            ? 1
            : System.Math.Min(m_model.Clips.Count, MaxClipGroups);
        if ((clipCount == 0) || (resource.Skeleton.Get == null))
        {
            m_crowdCount = count;
            AutoFrame(side);
            return;
        }

        List<List<Float4x4>> transforms = [];
        List<List<Color>> tints = [];
        List<List<uint>> poses = [];
        for (int g = 0; g < clipCount; ++g)
        {
            transforms.Add([]);
            tints.Add([]);
            poses.Add([]);
        }

        PoseAssignment assignment = AssignmentFor(m_posePolicy);
        for (int i = 0; i < count; ++i)
        {
            uint column = (uint)(i % side);
            uint row = (uint)(i / side);

            Transform transform = new Transform
            {
                Position = new Float3((column - half) * CharacterSpacing, FloorY,
                    (row - half) * CharacterSpacing),
                Scale = new Float3(m_model.Fit, m_model.Fit, m_model.Fit),
            };

            // Round robin, so the clips spread evenly across the grid rather than in blocks.
            int group = i % clipCount;
            transforms[group].Add(transform.ToMatrix());
            tints[group].Add(m_tintEnabled
                ? ClipTint(group)
                : new Color(1.0f, 1.0f, 1.0f, 1.0f));

            if (assignment == PoseAssignment.Explicit)
            {
                poses[group].Add(PoseIndexFor(column, row, (uint)side));
            }
        }

        BuildGroups(sets, animations, transforms, tints, poses, assignment, clipCount);

        m_crowdCount = count;
        m_clipGroups = clipCount;
        AutoFrame(side);
        m_frameTimeMs = 16.6f;

        int setsPerCharacter = m_mergeMeshes ? 1 : m_skinnedParts.Count;
        Console.WriteLine(
            $"AnimatedCrowd: characters={m_crowdCount}  sets/char={setsPerCharacter}  clips={clipCount}  poses={PoseCount}");
    }

    private void BuildGroups(InstancedMeshComponentManager sets,
        InstancedSkinningComponentManager animations, List<List<Float4x4>> transforms,
        List<List<Color>> tints, List<List<uint>> poses, PoseAssignment assignment,
        int clipCount)
    {
        List<StaticMesh?> drawMeshes = [];
        List<Material?> drawMaterials = [];

        // Per draw mesh, the list its submeshes index.
        List<List<Material?>> drawSubmeshMaterials = [];
        List<Proxy<Material>> modelMaterials = m_model.Resource!.Materials;

        if (m_mergeMeshes)
        {
            m_mergedMesh ??= SkinnedMeshMerge.Merge(m_skinnedParts);
            drawMeshes.Add(m_mergedMesh);
            drawMaterials.Add(m_skinnedParts[0].Material);

            // The merged mesh indexes the model's whole list, every index kept in place.
            List<Material?> all = [];
            foreach (Proxy<Material> material in modelMaterials)
            {
                all.Add(material.Get);
            }

            drawSubmeshMaterials.Add(all);
        }
        else
        {
            foreach (SkinnedPart part in m_skinnedParts)
            {
                drawMeshes.Add(part.Mesh);
                drawMaterials.Add(part.Material);

                // The part's own slots.
                List<Material?> own = [];
                foreach (int slot in part.Slots!)
                {
                    own.Add(((slot >= 0) && (slot < modelMaterials.Count))
                        ? modelMaterials[slot].Get
                        : null);
                }

                drawSubmeshMaterials.Add(own);
            }
        }

        for (int group = 0; group < clipCount; ++group)
        {
            if (transforms[group].Count == 0)
            {
                continue;
            }

            List<EntityHandle> targets = [];
            for (int p = 0; p < drawMeshes.Count; ++p)
            {
                EntityHandle entity = m_scene!.CreateEntity("crowd_part");
                ref InstancedMeshComponent component = ref sets.Add(entity);
                component.Mesh.SetDirect(drawMeshes[p]);

                // One material for the whole part, or one per submesh slot. COPIED into the
                // pool's own list, which it creates and frees.
                if (drawSubmeshMaterials[p].Count == 0)
                {
                    component.SetMaterial(drawMaterials[p]!);
                }
                else
                {
                    component.SetMaterials(
                        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                            drawSubmeshMaterials[p])!);
                }

                // BEFORE SetInstances: the version bump it makes is what uploads the tints.
                component.Tints ??= [];
                component.Tints.Clear();
                component.Tints.AddRange(tints[group]);

                component.PoseAssignment = assignment;

                // AN ARRAY where the Beef had a list, which is what the render data borrows.
                component.PoseIndices = (assignment == PoseAssignment.Explicit)
                    ? poses[group].ToArray()
                    : null;

                component.SetInstances(
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                        transforms[group]));
                m_crowdParts.Add(entity);
                targets.Add(entity);
            }

            EntityHandle animationEntity = m_scene!.CreateEntity("crowd_anim");
            ref InstancedSkinningComponent skinning = ref animations.Add(animationEntity);

            // Direct objects: there is no content to reference.
            skinning.Skeleton.SetDirect(m_model.Resource!.Skeleton.Get);
            Ref<AnimationClip> clip = new Ref<AnimationClip>(Guid.Empty);
            clip.SetDirect(m_model.Clips[group]);
            skinning.Clips ??= [];
            skinning.Clips.Add(clip);
            skinning.PoseCount = PoseCount;

            // By id, as a scene saves them.
            skinning.Targets ??= [];
            foreach (EntityHandle target in targets)
            {
                skinning.Targets.Add(new EntityRef(m_scene.GetEntityId(target)));
            }

            m_crowdParts.Add(animationEntity);
        }
    }

    /// A base colour per group plus a per character brightness jitter, so a group reads as one
    /// clip without looking like a flat block of paint.
    private Color ClipTint(int group)
    {
        Float3 colour = ClipColors[group % MaxClipGroups];
        float value = 0.7f + (m_random.NextFloat() * 0.5f);
        return new Color(colour.X * value, colour.Y * value, colour.Z * value, 1.0f);
    }

    /// Random is a function of the flat index, which the renderer computes itself. Everything
    /// else depends on the grid position the renderer cannot see.
    private static PoseAssignment AssignmentFor(PosePolicy policy) =>
        (policy == PosePolicy.Random) ? PoseAssignment.Hashed : PoseAssignment.Explicit;

    /// Wave is Explicit rather than the renderer's Sequential on purpose: Sequential uses a
    /// set's LOCAL index, and each clip set holds every nth character, so it would scramble the
    /// wave rather than draw one.
    private uint PoseIndexFor(uint column, uint row, uint side)
    {
        switch (m_posePolicy)
        {
            case PosePolicy.Wave:
                return PoseSelection.WavePose(column, row, PoseCount);

            case PosePolicy.Columns:
                return PoseSelection.ColumnPose(column, PoseCount);

            case PosePolicy.Clusters:
                return PoseSelection.ClusterPose(column, row, 4, PoseCount);

            case PosePolicy.Custom:
            {
                // Concentric rings, computed here rather than by a render helper: each
                // character's distance from the centre quantised into a bucket, so the phase
                // ripples outward.
                float centre = side * 0.5f;
                float dx = column - centre;
                float dz = row - centre;
                return (uint)MathF.Sqrt((dx * dx) + (dz * dz)) % PoseCount;
            }

            default:
                return 0;
        }
    }

    private void AutoFrame(int side)
    {
        float extent = ((side - 1.0f) * CharacterSpacing * 0.5f) + CharacterSize;

        float floorScale = System.Math.Max(1.0f, ((extent * 2.0f) + 40.0f) / FloorBaseSize);
        Transform floor = m_scene!.GetLocalTransform(m_floor);
        floor.Scale = new Float3(floorScale, 1.0f, floorScale);
        m_scene.SetLocalTransform(m_floor, floor);

        float targetY = FloorY + (CharacterSize * 0.5f);
        float distance = (extent / MathF.Tan(0.5236f)) + (CharacterSize * 2.0f);
        float height = (extent * 0.55f) + CharacterSize;

        m_fly.Position = new Float3(0.0f, targetY + height, distance);
        m_fly.Yaw = 0.0f;
        m_fly.Pitch = -MathF.Atan2(height, distance);

        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            ref CameraComponent camera = ref cameras.Edit(m_camera);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref camera))
            {
                camera.NearZ = 0.5f;
                camera.FarZ = distance + (extent * 2.0f) + 100.0f;
            }
        }
    }

    private void BuildHud(RenderSubsystem? render)
    {
        if (!m_showHud)
        {
            return;
        }

        _ = ImguiUi.Begin("Animated Crowd");

        float fps = (m_frameTimeMs > 0.001f) ? (1000.0f / m_frameTimeMs) : 0.0f;
        ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
            $"{fps:0} fps   {m_frameTimeMs:0.00} ms"));
        ImguiUi.Text(
            $"characters: {m_crowdCount}   clips: {m_clipGroups} x {PoseCount} poses ({m_clipGroups * (int)PoseCount} palettes/frame)");

        bool tint = m_tintEnabled;
        if (ImguiUi.Checkbox("Per instance tint (colour code by clip)", ref tint))
        {
            m_tintEnabled = tint;
            RebuildToCount(m_crowdCount);
        }

        bool merge = m_mergeMeshes;
        if (ImguiUi.Checkbox("Merge parts into one mesh", ref merge))
        {
            m_mergeMeshes = merge;
            RebuildToCount(m_crowdCount);
        }

        ImguiUi.SameLine();
        ImguiUi.TextDisabled($"({(m_mergeMeshes ? 1 : m_skinnedParts.Count)} sets/char)");

        int policy = (int)m_posePolicy;
        if (ImguiUi.Combo("Pose assignment", ref policy, PolicyNames))
        {
            m_posePolicy = (PosePolicy)policy;
            RebuildToCount(m_crowdCount);
        }

        bool single = m_singleClip;
        if (ImguiUi.Checkbox("Single clip (isolate the pose modes)", ref single))
        {
            m_singleClip = single;
            RebuildToCount(m_crowdCount);
        }

        if (render != null)
        {
            BuildRenderRows(render);
        }

        ImguiUi.Separator();
        if (ImguiUi.Button("+ batch (Space)"))
        {
            RebuildToCount(m_crowdCount + BatchSize);
        }

        ImguiUi.SameLine();
        if (ImguiUi.Button("- batch (Backspace)"))
        {
            RebuildToCount((m_crowdCount > BatchSize) ? (m_crowdCount - BatchSize) : 0);
        }

        ImguiUi.Text("H hides the panel, Esc exits");
        ImguiUi.Text("WASD and QE move, the right button looks, Shift is fast");
        ImguiUi.End();
    }

    private void BuildRenderRows(RenderSubsystem render)
    {
        ImguiUi.Separator();

        float exposure = render.Exposure;
        if (ImguiUi.SliderFloat("Exposure", ref exposure, 0.05f, 4.0f))
        {
            render.Exposure = exposure;
        }

        bool bloom = render.BloomEnabled;
        if (ImguiUi.Checkbox("Bloom", ref bloom))
        {
            render.BloomEnabled = bloom;
        }

        bool sharing = render.InstanceSharing;
        if (ImguiUi.Checkbox("Instance sharing (I)", ref sharing))
        {
            render.InstanceSharing = sharing;
        }

        bool culling = render.ViewCulling;
        if (ImguiUi.Checkbox("View frustum cull", ref culling))
        {
            render.ViewCulling = culling;
        }

        if (culling)
        {
            render.ViewCullStats(out uint culled, out uint total);
            ImguiUi.SameLine();
            ImguiUi.TextDisabled($"({culled}/{total} culled)");
        }

        ImguiUi.Separator();

        bool shadowsOn = false;
        LightComponentManager? lights = m_scene?.GetSystem<LightComponentManager>();
        if ((lights != null) && m_keyLight.IsAssigned)
        {
            ref LightComponent light = ref lights.Edit(m_keyLight);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref light))
            {
                shadowsOn = light.CastsShadows;
                if (ImguiUi.Checkbox("Directional shadows (K)", ref shadowsOn))
                {
                    light.CastsShadows = shadowsOn;
                }
            }
        }

        if (!shadowsOn)
        {
            ImguiUi.TextDisabled("(shadows off, which isolates the skinning throughput)");
        }

        // The scene's own reach (its environment settings).
        EnvironmentSystem? environment = m_scene?.GetSystem<EnvironmentSystem>();
        if (environment == null)
        {
            return;
        }

        float shadowDistance = environment.Environment.ShadowDistance;
        if (ImguiUi.SliderFloat("Distance", ref shadowDistance, 50.0f, 1000.0f, "%.0f"))
        {
            environment.Environment.ShadowDistance = shadowDistance;
        }

        float shadowFade = environment.Environment.ShadowFadeDistance;
        if (ImguiUi.SliderFloat("Far fade", ref shadowFade, 2.0f, 150.0f, "%.0f"))
        {
            environment.Environment.ShadowFadeDistance = shadowFade;
        }

        ImguiUi.TextDisabled(string.Create(CultureInfo.InvariantCulture,
            $"shadows fade out over the last {shadowFade:0} units"));
    }
}
