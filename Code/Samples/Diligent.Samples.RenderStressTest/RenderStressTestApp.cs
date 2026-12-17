using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Imgui;

namespace Diligent.Samples.RenderStressTest;

/// A deliberate worst case for the renderer: a flat grid of spheres arranged so the camera sees
/// ALL of them at once, which is what takes frustum culling out of the picture.
///
/// Two axes of stress, each defeating one optimisation. Unique materials defeat BATCHING, one
/// draw per sphere. The bob rewrites every transform each frame, so nothing can be cached as
/// static. MultiMesh is the opposite end: the whole grid as one instanced set.
///
/// Measuring, for numbers that compare across builds: `--spheres N` starts with N spheres,
/// `--bob` starts them moving (`--bob-count N` moves only the first N, the rest at rest),
/// `--unique` gives each its own material (no batching), `--taa` starts with TAA on (motion
/// vectors written), `--masked` makes the sphere materials alpha tested (the masked depth and
/// shadow variants), `--blended` makes them transparent (sorted by depth, no shadows),
/// `--multi-material` draws each sphere as two submeshes with a material each, and the base app's
/// `--measure N` (with `--measure-out &lt;file&gt;`) averages N frames from the profiler and exits,
/// and its `--no-mesh-scene` draws through per frame extraction instead of the retained mesh
/// scene. Measure a Release build; Debug says nothing about speed.
public sealed class RenderStressTestApp : DefaultApplication
{
    private const int SpheresPerBatch = 8000;
    private const float SphereSpacing = 1.5f;

    /// The base height above a floor the spheres have radius 0.5 on.
    private const float SphereHeight = 2.5f;
    private const float FloorBaseSize = 500.0f;

    private readonly List<Material> m_uniqueMaterials = [];
    private readonly List<EntityHandle> m_spheres = [];
    private readonly List<Float4x4> m_instanceTransforms = [];

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_sun = EntityHandle.Invalid;
    private EntityHandle m_ground = EntityHandle.Invalid;

    private StaticMesh? m_sphere;
    private StaticMesh? m_groundMesh;
    private Material? m_sharedMaterial;

    /// --multi-material's other half; null without it.
    private Material? m_secondMaterial;
    private Material? m_groundMaterial;
    private EntityHandle m_multiMeshEntity = EntityHandle.Invalid;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private int m_batchCount;
    private int m_gridSize;
    private bool m_unique;
    private bool m_bob;

    /// How many spheres the bob moves, the first ones; nought is all.
    private int m_bobCount;
    private bool m_multiMesh;
    private bool m_showStats = true;

    /// --spheres and --bob: the scene a measure starts with.
    private int m_startSpheres;
    private bool m_startBob;

    /// --taa: the measure starts with TAA on, a view that reads motion vectors.
    private bool m_startTaa;

    /// --masked: alpha tested sphere materials.
    private bool m_masked;

    /// --blended: transparent sphere materials.
    private bool m_blended;

    /// --multi-material: two submeshes, a material each.
    private bool m_multiMaterial;
    private float m_time;
    private float m_frameMs;

    private FlyCamera m_fly = new FlyCamera();

    /// Uncapped on purpose: a frame time that tracks the display's refresh measures the
    /// display, not the renderer. It tears, which is fine for a benchmark.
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

    /// The scene flags (see the class comment); --measure and the rest are the base's.
    public void ReadSceneArguments(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        for (int i = 0; i < args.Length; i++)
        {
            bool hasValue = (i + 1) < args.Length;
            if ((args[i] == "--spheres") && hasValue)
            {
                m_startSpheres = NumberArgument(args[++i]);
            }
            else if (args[i] == "--bob")
            {
                m_startBob = true;
            }
            else if ((args[i] == "--bob-count") && hasValue)
            {
                m_startBob = true;
                m_bobCount = NumberArgument(args[++i]);
            }
            else if (args[i] == "--unique")
            {
                // A material per sphere: every sphere draws alone.
                m_unique = true;
            }
            else if (args[i] == "--masked")
            {
                m_masked = true;
            }
            else if (args[i] == "--blended")
            {
                m_blended = true;
            }
            else if (args[i] == "--multi-material")
            {
                m_multiMaterial = true;
            }
            else if (args[i] == "--taa")
            {
                // A view that reads motion vectors.
                m_startTaa = true;
            }
        }
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        m_scene = PrimaryScenes.CreateScene("stress");
        m_fly.Position = new Float3(0.0f, 50.0f, 200.0f);
        m_fly.Pitch = -0.245f;

        // Enough ambient that the unlit hemispheres are not pure black, and no more: this is a
        // benchmark, not a beauty shot.
        EnvironmentSystem? environment = m_scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            environment.Environment.AmbientColor = new Color(0.349f, 0.381f, 0.437f, 1.0f);
            environment.Environment.AmbientIntensity = 0.30f;
        }

        // ONE material and ONE mesh for every sphere by default, which is exactly what lets the
        // renderer collapse the grid into a single instanced draw.
        m_sharedMaterial = MaterialPresets.CreatePbr("stress.shared",
            new Float4(0.7f, 0.7f, 0.7f, 1.0f), 0.1f, 0.4f);
        ApplyBlend(m_sharedMaterial);
        m_sphere = Primitives.Sphere(0.5f, 16, 8);
        if (m_multiMaterial)
        {
            // Two submeshes, the halves of its triangles, each drawn with its own material.
            int indices = (int)m_sphere.IndexCount;
            int half = (indices / 6) * 3;
            m_sphere.SubMeshes.Clear();
            m_sphere.SubMeshes.Add(new SubMesh(0, half, 0, PrimitiveType.Triangles));
            m_sphere.SubMeshes.Add(new SubMesh(half, indices - half, 1, PrimitiveType.Triangles));
            m_secondMaterial = MaterialPresets.CreatePbr("stress.second",
                new Float4(0.9f, 0.5f, 0.2f, 1.0f), 0.0f, 0.6f);
            ApplyBlend(m_secondMaterial);
        }

        MeshComponentManager? meshes = m_scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            m_ground = m_scene.CreateEntity("ground");
            m_scene.SetLocalPosition(m_ground, new Float3(0.0f, 0.0f, 0.0f));

            m_groundMesh = Primitives.Plane(FloorBaseSize, FloorBaseSize);
            m_groundMaterial = MaterialPresets.CreatePbr("stress.ground",
                new Float4(0.3f, 0.3f, 0.3f, 1.0f), 0.0f, 0.8f);

            ref MeshComponent mesh = ref meshes.Add(m_ground);
            mesh.Mesh.SetDirect(m_groundMesh);
            mesh.SetMaterial(m_groundMaterial);
        }

        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            m_sun = m_scene.CreateEntity("sun");
            Transform transform = m_scene.GetLocalTransform(m_sun);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.9f)
                * Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 0.5f);
            m_scene.SetLocalTransform(m_sun, transform);

            ref LightComponent light = ref lights.Add(m_sun);
            light.Type = LightType.Directional;
            light.Color = new Color(1.0f, 0.95f, 0.9f, 1.0f);
            light.Intensity = 1.5f;
            light.CastsShadows = true;
        }

        m_camera = m_scene.CreateEntity("camera");
        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            ref CameraComponent camera = ref cameras.Add(m_camera);

            // Sixty degrees.
            camera.FovYRadians = 1.04719755f;
            camera.NearZ = 0.1f;
            camera.FarZ = 2000.0f;
            camera.ClearColor = new Color(0.04f, 0.05f, 0.07f, 1.0f);
        }

        PushCameraToEntity();

        if (m_startSpheres > 0)
        {
            // The measured scene: whole batches, then the rest in one.
            for (int left = m_startSpheres; left > 0; left -= SpheresPerBatch)
            {
                AddSphereBatch(System.Math.Min(left, SpheresPerBatch));
            }

            m_bob = m_startBob;
            if (m_startTaa)
            {
                RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
                if (render != null)
                {
                    render.TaaEnabled = true;
                }
            }

            // The HUD costs a frame something; a measure leaves it out.
            m_showStats = !Measuring;
            SetMeasureLabel(string.Create(CultureInfo.InvariantCulture,
                $"{m_startSpheres} spheres, bob {(m_bob ? "on" : "off")}, unique materials {(m_unique ? "on" : "off")}, taa {(m_startTaa ? "on" : "off")}"));
        }
        else
        {
            // Start with one batch.
            AddSphereBatch();
        }

        // The sky and sun together are bright enough that the tone mapper washes out at one.
        RenderSubsystem? renderer = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (renderer != null)
        {
            renderer.Exposure = 0.5f;
        }

        Console.WriteLine("=== Render Stress Test ===");
        Console.WriteLine("  Space: +8000 spheres   Backspace: -8000");
        Console.WriteLine("  U: unique materials (defeats batching)");
        Console.WriteLine("  B: sin wave bob (defeats static caching)");
        Console.WriteLine("  M: MultiMesh (the whole grid as ONE instanced set)");
        Console.WriteLine("  H: the panel   K: directional shadows   Esc: exit");
        Console.WriteLine("==========================");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        m_frameMs = (m_frameMs * 0.9f) + (deltaTime * 1000.0f * 0.1f);

        IInputManager? input = host.Shell?.Input;
        if (m_overlay != null)
        {
            m_overlay.NewFrame(input, deltaTime);
            BuildHud(host.Subsystems.GetSubsystem<RenderSubsystem>());
        }

        if ((m_scene == null) || (input == null))
        {
            return;
        }

        HandleKeys(host, input.Keyboard);

        m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
        PushCameraToEntity();

        m_time += deltaTime;
        if (m_bob)
        {
            ApplyBob();
        }
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        // The default render path reads the aspect from the component, so it has to track the
        // backbuffer or a resize stretches the scene.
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
        base.OnShutdown(host);
        Console.WriteLine("=== Stress Test Shutdown ===");
    }

    // ---- the controls ----

    private void HandleKeys(IApplicationHost host, IKeyboard keyboard)
    {
        if (keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
            return;
        }

        if (keyboard.IsKeyPressed(KeyCode.Space))
        {
            AddSphereBatch();
        }

        if (keyboard.IsKeyPressed(KeyCode.Backspace))
        {
            RemoveLastBatch();
        }

        if (keyboard.IsKeyPressed(KeyCode.U))
        {
            m_unique = !m_unique;
            RebuildSphereMaterials();
            Console.WriteLine(m_unique
                ? "Unique materials: ON (a draw per sphere)"
                : "Unique materials: OFF (shared, batched)");
        }

        if (keyboard.IsKeyPressed(KeyCode.B))
        {
            m_bob = !m_bob;
            Console.WriteLine(m_bob
                ? "Sin wave bob: ON (transforms rewritten every frame)"
                : "Sin wave bob: OFF");
        }

        if (keyboard.IsKeyPressed(KeyCode.M))
        {
            m_multiMesh = !m_multiMesh;
            RebuildMultiMesh();
            Console.WriteLine(m_multiMesh
                ? "MultiMesh: ON (the whole grid as one instanced set)"
                : "MultiMesh: OFF (per entity spheres)");
        }

        if (keyboard.IsKeyPressed(KeyCode.H))
        {
            m_showStats = !m_showStats;
        }

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render != null)
        {
            if (keyboard.IsKeyPressed(KeyCode.T))
            {
                render.TaaEnabled = !render.TaaEnabled;
                Console.WriteLine(render.TaaEnabled
                    ? "TAA: ON (motion vectors active)"
                    : "TAA: OFF");
            }

            if (keyboard.IsKeyPressed(KeyCode.I))
            {
                render.InstanceSharing = !render.InstanceSharing;
                Console.WriteLine(render.InstanceSharing
                    ? "Instance sharing: ON (the prepass builds once, the forward pass reuses)"
                    : "Instance sharing: OFF (the forward pass refills)");
            }
        }

        if (keyboard.IsKeyPressed(KeyCode.K) && m_sun.IsAssigned)
        {
            LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
            if (lights != null)
            {
                ref LightComponent light = ref lights.Edit(m_sun);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref light))
                {
                    light.CastsShadows = !light.CastsShadows;
                    Console.WriteLine(light.CastsShadows
                        ? "Directional shadows: ON (cascaded)"
                        : "Directional shadows: OFF");
                }
            }
        }
    }

    /// Rewrites every sphere's height each frame, phased from its own position so the grid
    /// ripples rather than pulsing as one block. The phase comes from the position rather than
    /// the index, so it stays put as the grid widens.
    private void ApplyBob()
    {
        const float Amplitude = 1.0f;
        const float Speed = 2.0f;

        int moving = (m_bobCount > 0)
            ? System.Math.Min(m_bobCount, m_spheres.Count)
            : m_spheres.Count;
        for (int i = 0; i < moving; ++i)
        {
            EntityHandle entity = m_spheres[i];
            Transform transform = m_scene!.GetLocalTransform(entity);
            float phase = (transform.Position.X + transform.Position.Z) * 0.2f;

            // AROUND the base height rather than from it, so the spheres stay clear of the
            // floor and their shadows stay separate.
            transform.Position.Y = SphereHeight
                + (MathF.Sin((m_time * Speed) + phase) * Amplitude);
            m_scene.SetLocalTransform(entity, transform);
        }
    }

    // ---- the grid ----

    /// The ring of the square spiral that sphere `index` sits on: ring 0 is the centre, and ring
    /// k holds the 8k indices from (2k-1)^2 to (2k+1)^2 - 1.
    private static int SpiralRing(int index)
    {
        int k = (int)MathF.Ceiling((MathF.Sqrt(index + 1) - 1.0f) * 0.5f);

        // The square root is a float: settle k on the integers.
        while ((k > 0) && (((2 * k) - 1) * ((2 * k) - 1) > index))
        {
            --k;
        }

        while ((((2 * k) + 1) * ((2 * k) + 1)) <= index)
        {
            ++k;
        }

        return k;
    }

    /// Where sphere `index` sits: on a square spiral of rings around the centre, SphereSpacing
    /// apart. Every index has one spot whatever the count, no two share one, and any count fills
    /// a centred square (its last ring in part), so spheres added later leave the others where
    /// they are.
    private static Float3 SphereTranslation(int index)
    {
        int gx = 0;
        int gz = 0;
        if (index > 0)
        {
            // Ring k is walked as four sides of 2k spots each.
            int k = SpiralRing(index);
            int t = index - (((2 * k) - 1) * ((2 * k) - 1));
            int along = t % (2 * k);
            switch (t / (2 * k))
            {
                case 0:
                    gx = k;
                    gz = -k + 1 + along;
                    break;

                case 1:
                    gx = k - 1 - along;
                    gz = k;
                    break;

                case 2:
                    gx = -k;
                    gz = k - 1 - along;
                    break;

                default:
                    gx = -k + 1 + along;
                    gz = -k;
                    break;
            }
        }

        return new Float3(gx * SphereSpacing, SphereHeight, gz * SphereSpacing);
    }

    private static int NumberArgument(string text) =>
        (int.TryParse(text, CultureInfo.InvariantCulture, out int value) && (value > 0))
            ? value
            : 0;

    /// Spawns a batch of spheres (SpheresPerBatch, or fewer for a small scene) on the spiral. A
    /// position depends only on its index, so the existing spheres keep theirs as the square
    /// grows.
    private void AddSphereBatch(int count = SpheresPerBatch)
    {
        int startIndex = m_multiMesh ? m_instanceTransforms.Count : m_spheres.Count;
        int newTotal = startIndex + count;

        // The side of the square the spiral fills.
        m_gridSize = (2 * SpiralRing(newTotal - 1)) + 1;

        if (m_multiMesh)
        {
            for (int i = 0; i < count; ++i)
            {
                m_instanceTransforms.Add(
                    Float4x4.Translation(SphereTranslation(startIndex + i)));
            }
        }
        else
        {
            MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
            if (meshes == null)
            {
                return;
            }

            for (int i = 0; i < count; ++i)
            {
                int index = startIndex + i;
                EntityHandle entity = m_scene.CreateEntity("sphere");
                m_scene.SetLocalPosition(entity, SphereTranslation(index));

                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(m_sphere);
                AssignSphereMaterial(ref mesh, index);
                m_spheres.Add(entity);
            }
        }

        ++m_batchCount;
        FitFloorAndCamera();
        if (m_multiMesh)
        {
            PushMultiMesh();
        }

        PrintCounts();
    }

    private void RemoveLastBatch()
    {
        if (m_batchCount <= 0)
        {
            return;
        }

        if (m_multiMesh)
        {
            int remove = System.Math.Min(SpheresPerBatch, m_instanceTransforms.Count);
            m_instanceTransforms.RemoveRange(m_instanceTransforms.Count - remove, remove);
        }
        else
        {
            int remove = System.Math.Min(SpheresPerBatch, m_spheres.Count);
            for (int i = 0; i < remove; ++i)
            {
                EntityHandle last = m_spheres[^1];
                m_spheres.RemoveAt(m_spheres.Count - 1);
                m_scene!.DestroyEntity(last);
                if (m_unique && (m_uniqueMaterials.Count != 0))
                {
                    m_uniqueMaterials.RemoveAt(m_uniqueMaterials.Count - 1);
                }
            }
        }

        --m_batchCount;
        FitFloorAndCamera();
        if (m_multiMesh)
        {
            PushMultiMesh();
        }

        PrintCounts();
    }

    /// The floor grows with the grid and the camera pulls back to frame it, so every sphere
    /// stays visible: the moment one falls outside the frustum the benchmark stops being a worst
    /// case.
    private void FitFloorAndCamera()
    {
        float gridWidth = m_gridSize * SphereSpacing;

        float scale = System.Math.Max(0.1f, (gridWidth + 40.0f) / FloorBaseSize);
        Transform floor = m_scene!.GetLocalTransform(m_ground);
        floor.Scale = new Float3(scale, 1.0f, scale);
        m_scene.SetLocalTransform(m_ground, floor);

        float extent = (gridWidth * 0.5f) + 6.0f;

        // Half of sixty degrees.
        float distance = (extent / MathF.Tan(0.5236f)) + 10.0f;
        float height = (extent * 0.55f) + SphereHeight;

        m_fly.Position = new Float3(0.0f, SphereHeight + height, distance);
        m_fly.Yaw = 0.0f;
        m_fly.Pitch = -MathF.Atan2(height, distance);

        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            ref CameraComponent camera = ref cameras.Edit(m_camera);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref camera))
            {
                // Never far cull a sphere.
                camera.FarZ = distance + (extent * 2.0f) + 200.0f;
            }
        }

        PushCameraToEntity();
    }

    private void AssignSphereMaterial(ref MeshComponent mesh, int index)
    {
        Material first = m_sharedMaterial!;
        if (m_unique)
        {
            float hue = (index % 360) / 360.0f;
            Float3 colour = HueRamp.HsvToRgb(hue, 0.8f, 0.9f);
            first = MaterialPresets.CreatePbr("stress.unique",
                new Float4(colour.X, colour.Y, colour.Z, 1.0f), 0.1f, 0.4f);
            ApplyBlend(first);
            m_uniqueMaterials.Add(first);
        }

        if (m_secondMaterial != null)
        {
            mesh.SetMaterials([first, m_secondMaterial]);
        }
        else
        {
            mesh.SetMaterial(first);
        }

        mesh.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    }

    private void ApplyBlend(Material material)
    {
        if (m_blended)
        {
            material.Pipeline.BlendMode = BlendMode.AlphaBlend;
            material.Pipeline.DepthMode = DepthMode.ReadOnly;
        }
        else if (m_masked)
        {
            material.Pipeline.BlendMode = BlendMode.Masked;
        }
    }

    /// Rebuilt from scratch rather than patched, so the material count tracks the mode exactly:
    /// in shared mode every unique material goes.
    private void RebuildSphereMaterials()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        m_uniqueMaterials.Clear();
        for (int i = 0; i < m_spheres.Count; ++i)
        {
            ref MeshComponent mesh = ref meshes.Edit(m_spheres[i]);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref mesh))
            {
                AssignSphereMaterial(ref mesh, i);
            }
        }
    }

    private void PushMultiMesh()
    {
        InstancedMeshComponentManager? sets =
            m_scene!.GetSystem<InstancedMeshComponentManager>();
        if (sets == null)
        {
            return;
        }

        if (m_instanceTransforms.Count == 0)
        {
            if (m_multiMeshEntity.IsAssigned)
            {
                m_scene.DestroyEntity(m_multiMeshEntity);
                m_multiMeshEntity = EntityHandle.Invalid;
            }

            return;
        }

        if (!m_multiMeshEntity.IsAssigned)
        {
            m_multiMeshEntity = m_scene.CreateEntity("multimesh");
        }

        ref InstancedMeshComponent set = ref sets.Has(m_multiMeshEntity)
            ? ref sets.Edit(m_multiMeshEntity)
            : ref sets.Add(m_multiMeshEntity);
        set.Mesh.SetDirect(m_sphere);
        set.SetMaterial(m_sharedMaterial!);
        set.SetInstances(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
            m_instanceTransforms));
    }

    /// Entering MultiMesh mode DESTROYS the per entity spheres rather than hiding them, which is
    /// what makes the extract genuinely constant time: a hidden entity is still walked.
    private void RebuildMultiMesh()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        if (m_multiMesh)
        {
            m_instanceTransforms.Clear();
            foreach (EntityHandle entity in m_spheres)
            {
                m_instanceTransforms.Add(m_scene.GetWorldMatrix(entity));
            }

            foreach (EntityHandle entity in m_spheres)
            {
                m_scene.DestroyEntity(entity);
            }

            m_spheres.Clear();

            // The set draws with one shared material, so the unique ones have nothing left
            // pointing at them.
            m_uniqueMaterials.Clear();
            PushMultiMesh();
        }
        else
        {
            if (m_multiMeshEntity.IsAssigned)
            {
                m_scene.DestroyEntity(m_multiMeshEntity);
                m_multiMeshEntity = EntityHandle.Invalid;
            }

            for (int i = 0; i < m_instanceTransforms.Count; ++i)
            {
                // Translation only, so the position row is the whole transform.
                Float4x4 matrix = m_instanceTransforms[i];
                EntityHandle entity = m_scene.CreateEntity("sphere");
                m_scene.SetLocalPosition(entity,
                    new Float3(matrix.M[3][0], matrix.M[3][1], matrix.M[3][2]));

                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(m_sphere);
                AssignSphereMaterial(ref mesh, i);
                m_spheres.Add(entity);
            }

            m_instanceTransforms.Clear();
        }

        PrintCounts();
    }

    private void PrintCounts()
    {
        int count = m_multiMesh ? m_instanceTransforms.Count : m_spheres.Count;
        int materials = (m_multiMesh || !m_unique) ? 1 : m_uniqueMaterials.Count;
        string tag = m_multiMesh ? "  [multimesh]" : string.Empty;
        Console.WriteLine(
            $"  spheres {count}  batches {m_batchCount}  grid {m_gridSize}x{m_gridSize}  materials {materials}{tag}");
    }

    private void PushCameraToEntity()
    {
        if (m_scene == null)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);
    }

    private void BuildHud(RenderSubsystem? render)
    {
        if (!m_showStats)
        {
            return;
        }

        _ = ImguiUi.Begin("Render Stress Test");

        float fps = (m_frameMs > 0.001f) ? (1000.0f / m_frameMs) : 0.0f;
        ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
            $"{fps:0} fps   {m_frameMs:0.00} ms"));

        string label = m_multiMesh ? "instances" : "spheres";
        int count = m_multiMesh ? m_instanceTransforms.Count : m_spheres.Count;
        ImguiUi.Text(
            $"{label} {count}   batches {m_batchCount}   grid {m_gridSize}x{m_gridSize}");
        ImguiUi.Separator();

        if (ImguiUi.Button("+ batch (Space)"))
        {
            AddSphereBatch();
        }

        ImguiUi.SameLine();
        if (ImguiUi.Button("- batch (Backspace)"))
        {
            RemoveLastBatch();
        }

        bool unique = m_unique;
        if (ImguiUi.Checkbox("Unique materials (U)", ref unique))
        {
            m_unique = unique;
            RebuildSphereMaterials();
        }

        _ = ImguiUi.Checkbox("Sin wave bob (B)", ref m_bob);

        bool multiMesh = m_multiMesh;
        if (ImguiUi.Checkbox("MultiMesh: the whole grid as one instanced set (M)",
            ref multiMesh))
        {
            m_multiMesh = multiMesh;
            RebuildMultiMesh();
        }

        if (render != null)
        {
            BuildRenderRows(render);
        }

        if (m_sun.IsAssigned)
        {
            LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
            if (lights != null)
            {
                ref LightComponent light = ref lights.Edit(m_sun);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref light))
                {
                    bool shadows = light.CastsShadows;
                    if (ImguiUi.Checkbox("Directional shadows (K)", ref shadows))
                    {
                        light.CastsShadows = shadows;
                    }
                }
            }
        }

        ImguiUi.Separator();
        ImguiUi.Text("H hides the panel");
        ImguiUi.Text("WASD and QE move, the right button looks, Shift is fast, Esc exits");
        ImguiUi.End();
    }

    private void BuildRenderRows(RenderSubsystem render)
    {
        bool taa = render.TaaEnabled;
        if (ImguiUi.Checkbox("TAA (T)", ref taa))
        {
            render.TaaEnabled = taa;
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

        // The scene's own reach (its environment settings).
        EnvironmentSystem? environment = m_scene!.GetSystem<EnvironmentSystem>();
        if (environment == null)
        {
            return;
        }

        float shadowDistance = environment.Environment.ShadowDistance;
        if (ImguiUi.SliderFloat("Shadow dist", ref shadowDistance, 50.0f, 1000.0f, "%.0f"))
        {
            environment.Environment.ShadowDistance = shadowDistance;
        }

        float shadowFade = environment.Environment.ShadowFadeDistance;
        if (ImguiUi.SliderFloat("Shadow fade", ref shadowFade, 2.0f, 150.0f, "%.0f"))
        {
            environment.Environment.ShadowFadeDistance = shadowFade;
        }
    }
}
