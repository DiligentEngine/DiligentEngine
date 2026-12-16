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
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Imgui;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.AnimStressTest;

/// A skinning benchmark: a square grid of the same character, each with its own animation
/// player over ONE shared skeleton, mesh and clip set.
///
/// Shared resources and per instance players on purpose: that is what isolates the cost being
/// measured. Duplicating the meshes would measure memory bandwidth instead.
public sealed class AnimStressTestApp : DefaultApplication
{
    private const int BatchSize = 25;
    private const float CharacterSpacing = 8.0f;

    /// The auto fit target, which the floor and the framing are both sized against.
    private const float CharacterSize = 6.0f;
    private const float FloorY = -7.0f;
    private const float FloorBaseSize = 120.0f;
    private const string OutputDir = "Output/AnimStressTest";
    private const string ModelFile = "Samples/Models/QuaterniusCharacter/glTF/Character.gltf";

    private readonly CookedModel m_model = new CookedModel();
    private readonly List<EntityHandle> m_instances = [];

    private Scene? m_scene;

    /// --characters N: start with N in place of one batch.
    private int m_startCharacters;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_floor = EntityHandle.Invalid;

    private StaticMesh? m_floorMesh;
    private Material? m_floorMaterial;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private Diligent.Core.Random m_random = new Diligent.Core.Random(0x9E3779B97F4A7C15UL);
    private FlyCamera m_fly = new FlyCamera();
    private float m_frameTimeMs = 16.6f;
    private bool m_showHud = true;

    /// Uncapped, so the frame time is the skinning cost rather than the display's refresh.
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

    /// `--characters N` starts with N characters, for measures that compare across builds (with
    /// the base app's --measure).
    public void ReadSceneArguments(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        for (int i = 0; (i + 1) < args.Length; i++)
        {
            if (args[i] == "--characters")
            {
                m_startCharacters =
                    (int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out int value)
                        && (value > 0))
                        ? value
                        : 0;
            }
        }
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        m_scene = PrimaryScenes.CreateScene("animstress");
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
            // Dark, so the lit characters carry the image rather than the backdrop.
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

        // ONE shadow casting key light and nothing else: extra lights would measure shading
        // rather than the skinning this is here to time.
        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            EntityHandle key = m_scene.CreateEntity("keyLight");
            Transform transform = m_scene.GetLocalTransform(key);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.9f)
                * Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 0.5f);
            m_scene.SetLocalTransform(key, transform);

            ref LightComponent light = ref lights.Add(key);
            light.Type = LightType.Directional;
            light.Color = new Color(1.0f, 0.97f, 0.92f, 1.0f);
            light.Intensity = 2.5f;
            light.CastsShadows = true;
        }

        LoadModel(host);

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render != null)
        {
            // The sky and sun together wash out at one.
            render.Exposure = 0.5f;
        }

        Console.WriteLine(
            "AnimStressTest: Space adds a batch, Backspace removes one, H hides the");
        Console.WriteLine("panel, Esc exits.");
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

        // The animation subsystem ticks every player itself, in the scene's post update phase,
        // so there is nothing to drive by hand here.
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
        Console.WriteLine("AnimStressTest: shutting down.");
    }

    /// False when the application asked to exit, so the caller stops touching the scene.
    private bool HandleKeys(IApplicationHost host, IKeyboard keyboard)
    {
        if (keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
            return false;
        }

        if (keyboard.IsKeyPressed(KeyCode.Space))
        {
            AddBatch();
        }

        if (keyboard.IsKeyPressed(KeyCode.Backspace))
        {
            RemoveBatch();
        }

        if (keyboard.IsKeyPressed(KeyCode.H))
        {
            m_showHud = !m_showHud;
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

    private void LoadModel(IApplicationHost host)
    {
        IDevice? device = host.Graphics?.Raw;
        if (!m_model.Open(DataPath(OutputDir), device))
        {
            return;
        }

        // The model lives in the repository's data, found by walking up from wherever this was
        // run. A checkout without it simply shows the empty stage.
        string path = DataPath(ModelFile);
        if (!FileExists(path))
        {
            Console.WriteLine(
                $"AnimStressTest: no model at {ModelFile}, showing an empty stage.");
            return;
        }

        if (!m_model.Cook("Char", path, CharacterSize))
        {
            return;
        }

        RebuildToCount((m_startCharacters > 0) ? m_startCharacters : BatchSize);
    }

    // ---- the grid ----

    private void AddBatch() => RebuildToCount(m_instances.Count + BatchSize);

    private void RemoveBatch()
    {
        int count = m_instances.Count;
        RebuildToCount((count > BatchSize) ? (count - BatchSize) : 0);
    }

    /// Rebuilt wholesale rather than grown, because the grid is RE CENTRED every time: adding
    /// to one edge would drift the whole field off the floor.
    private void RebuildToCount(int count)
    {
        foreach (EntityHandle instance in m_instances)
        {
            // Recurses, so the hierarchy goes with it.
            m_scene!.DestroyEntity(instance);
        }

        m_instances.Clear();

        int side = (count == 0) ? 1 : (int)MathF.Ceiling(MathF.Sqrt(count));
        float half = (side - 1.0f) * 0.5f;
        for (int i = 0; i < count; ++i)
        {
            float x = ((i % side) - half) * CharacterSpacing;
            float z = ((i / side) - half) * CharacterSpacing;
            SpawnInstance(new Float3(x, FloorY, z));
        }

        AutoFrame(side);

        // The rebuild hitch would otherwise skew the next few readings.
        m_frameTimeMs = 16.6f;
        Console.WriteLine($"AnimStressTest: characters={m_instances.Count}");
    }

    /// One instance: the model's node hierarchy under a scaled root, mesh nodes pointing at the
    /// SHARED cooked meshes, and its own player over the shared skeleton.
    private void SpawnInstance(Float3 position)
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        ModelResource? resource = m_model.Resource;
        if ((meshes == null) || (resource == null))
        {
            return;
        }

        EntityHandle root = m_scene.CreateEntity("char");
        Transform rootTransform = new Transform
        {
            Position = position,
            Scale = new Float3(m_model.Fit, m_model.Fit, m_model.Fit),
        };
        m_scene.SetLocalTransform(root, rootTransform);

        List<EntityHandle> entities = [];
        List<EntityHandle> skinned = [];
        List<int> slots = [];
        List<Material?> materials = [];

        foreach (ModelNode node in resource.Nodes)
        {
            EntityHandle entity = m_scene.CreateEntity(node.Name);
            m_scene.SetLocalTransform(entity, node.LocalTransform);
            entities.Add(entity);
        }

        for (int i = 0; i < resource.Nodes.Count; ++i)
        {
            ModelNode node = resource.Nodes[i];

            // A top level node hangs off the SCALED root, which is what applies the auto fit to
            // the whole hierarchy at once.
            m_scene.SetParent(entities[i],
                ((node.ParentIndex >= 0) && (node.ParentIndex < entities.Count))
                    ? entities[node.ParentIndex]
                    : root);

            if ((node.MeshIndex < 0) || (node.MeshIndex >= resource.Meshes.Count))
            {
                continue;
            }

            StaticMesh? mesh = resource.Mesh(node.MeshIndex);
            if (mesh == null)
            {
                continue;
            }

            ref MeshComponent component = ref meshes.Add(entities[i]);
            component.Mesh.SetDirect(mesh);
            component.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

            // The mesh's own material list, its slots; slot zero covers an out of range index.
            resource.MeshMaterialIndices(node.MeshIndex, slots);
            materials.Clear();
            foreach (int slot in slots)
            {
                materials.Add(((slot >= 0) && (slot < resource.Materials.Count))
                    ? resource.Materials[slot].Get
                    : null);
            }

            component.SetMaterials(System.Runtime.InteropServices.CollectionsMarshal
                .AsSpan(materials)!);
            if (resource.MeshSkinned[node.MeshIndex])
            {
                skinned.Add(entities[i]);
            }
        }

        AttachAnimation(root, skinned);
        m_instances.Add(root);
    }

    /// A random clip, a jittered speed and a random start time: without all three the crowd
    /// moves in lockstep, which looks like one animation rather than a hundred.
    private void AttachAnimation(EntityHandle root, List<EntityHandle> skinned)
    {
        ModelResource? resource = m_model.Resource;
        if ((resource?.Skeleton.Get == null) || (m_model.Clips.Count == 0)
            || (skinned.Count == 0))
        {
            return;
        }

        SkeletalAnimationComponentManager? animations =
            m_scene!.GetSystem<SkeletalAnimationComponentManager>();
        if (animations == null)
        {
            return;
        }

        AnimationClip clip = m_model.Clips[m_random.NextInt(0, m_model.Clips.Count - 1)];
        ref SkeletalAnimationComponent component = ref animations.Add(root);
        component.Skeleton.SetDirect(resource.Skeleton.Get);
        component.Clip.SetDirect(clip);

        component.MeshEntities ??= [];
        foreach (EntityHandle entity in skinned)
        {
            component.MeshEntities.Add(new EntityRef(m_scene.GetEntityId(entity)));
        }

        component.Speed = 0.85f + (m_random.NextFloat() * 0.3f);
        component.StartTime = (clip.Duration > 0.0f)
            ? (m_random.NextFloat() * clip.Duration)
            : 0.0f;
    }

    /// Frames the whole grid and grows the floor under it. The far plane goes with them, or the
    /// back rows would be culled and the measurement would flatter itself.
    private void AutoFrame(int side)
    {
        float extent = ((side - 1.0f) * CharacterSpacing * 0.5f) + CharacterSize;

        float floorScale = System.Math.Max(1.0f,
            ((extent * 2.0f) + 40.0f) / FloorBaseSize);
        Transform floor = m_scene!.GetLocalTransform(m_floor);
        floor.Scale = new Float3(floorScale, 1.0f, floorScale);
        m_scene.SetLocalTransform(m_floor, floor);

        float targetY = FloorY + (CharacterSize * 0.5f);

        // Half of sixty degrees.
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

        _ = ImguiUi.Begin("Anim Stress Test");

        float fps = (m_frameTimeMs > 0.001f) ? (1000.0f / m_frameTimeMs) : 0.0f;
        ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
            $"{fps:0} fps   {m_frameTimeMs:0.00} ms"));
        ImguiUi.Text($"characters: {m_instances.Count}");

        if (render != null)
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
            ImguiUi.Text("Directional shadows");

            // The scene's own reach (its environment settings).
            EnvironmentSystem? environment = m_scene!.GetSystem<EnvironmentSystem>();
            if (environment != null)
            {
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

        ImguiUi.Separator();
        if (ImguiUi.Button("+ batch (Space)"))
        {
            AddBatch();
        }

        ImguiUi.SameLine();
        if (ImguiUi.Button("- batch (Backspace)"))
        {
            RemoveBatch();
        }

        ImguiUi.Text("H hides the panel, Esc exits");
        ImguiUi.Text("WASD and QE move, the right button looks, Shift is fast");
        ImguiUi.End();
    }
}
