using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.Materials;
using Diligent.Pipeline.Core;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Diligent.VFS;
using Imgui;
using Particles;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.ParticleFX;

/// The particle showcase: sixteen systems on a 4x4 grid, one per cell, plus the authoring
/// pipeline running live in front of it.
///
/// A grid rather than one effect at a time, because what most of these demonstrate only reads
/// against its neighbours: two mesh cells that differ only in their material, a soft particle
/// A/B, local against world space.
public sealed class ParticleFXApp : DefaultApplication
{
    private const float CellSpacing = 15.0f;
    private const int GridColumns = 4;
    private const string CookedOutputDir = "Output/ParticleFX";

    private static readonly string[] CellNames =
    [
        "fountain", "mesh solid", "mesh glow", "embers",
        "haze", "trail", "collision", "orbit (local)",
        "smoke", "fire", "campfire", "fireworks",
        "tornado", "explosion", "magic circle", "fireflies",
    ];

    /// Every effect is kept here and borrowed by its component, which is the code path the
    /// component documents.
    private readonly List<ParticleEffect> m_effects = [];
    private readonly List<StaticMesh> m_meshes = [];
    private readonly List<Material> m_materials = [];

    /// The engine composition's headless factory set, the cooked effect's among them.
    private readonly ResourceFactorySet m_cookedFactories = new ResourceFactorySet();

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_localEmitter = EntityHandle.Invalid;
    private EntityHandle m_cookedEmitter = EntityHandle.Invalid;

    private ParticleEffect? m_fountain;
    private ParticleEffect? m_embers;
    private ParticleEffect? m_haze;

    private BlastAtlas? m_blastAtlas;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    // The cooked demo's own stack, kept alive for as long as the bound effect is.
    private NativeFileSystem? m_cookedMount;
    private ContentDatabase? m_cookedDatabase;
    private ResourceManager? m_cookedResources;
    private bool m_haveCooked;

    private FlyCamera m_fly = new FlyCamera();
    private float m_frameSmooth = 0.016f;
    private float m_orbitTime;
    private bool m_softOn = true;
    private float m_softDistance = 2.0f;

    /// Uncapped, so the frame time reflects the sim and draw cost rather than the display.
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

        // Dear ImGui and particles are plugins: this process's host enables them. Dear ImGui
        // adds its own subsystem from what the app offers (its graphics device and data mount).
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["imgui", "particles"], new PluginLoadReport());
        }

        m_overlay = host.Subsystems.GetSubsystem<ImguiSubsystem>();
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        m_scene = PrimaryScenes.CreateScene("particlefx");

        // Dim and cool, so the additive particles pop against the lit floor rather than
        // washing into it.
        EnvironmentSystem? environment = m_scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            environment.Environment.AmbientColor = new Color(0.10f, 0.12f, 0.18f, 1.0f);
            environment.Environment.AmbientIntensity = 0.4f;
        }

        m_camera = m_scene.CreateEntity("camera");
        m_scene.SetLocalPosition(m_camera, new Float3(0.0f, 34.0f, 52.0f));
        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            cameras.Add(m_camera).ClearColor = new Color(0.02f, 0.02f, 0.04f, 1.0f);
        }

        m_fly.Position = new Float3(0.0f, 34.0f, 52.0f);
        m_fly.Pitch = -0.55f;

        BuildStage();
        BuildShowcase(host);
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);
        m_frameSmooth = (m_frameSmooth * 0.9f) + (deltaTime * 0.1f);

        IInputManager? input = host.Shell?.Input;
        if (m_overlay != null)
        {
            m_overlay.NewFrame(input, deltaTime);
            BuildHud();
        }

        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
        }

        if (m_scene == null)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);

        // Orbiting the local space emitter is the whole demonstration of cell seven: the cloud
        // rides along rigidly instead of streaming out behind.
        m_orbitTime += deltaTime;
        Float3 centre = CellPosition(7);
        m_scene.SetLocalPosition(m_localEmitter,
            new Float3(centre.X + (2.5f * MathF.Cos(m_orbitTime * 1.5f)), centre.Y + 1.5f,
                centre.Z + (2.5f * MathF.Sin(m_orbitTime * 1.5f))));

        LabelCells(host);
    }

    /// The atlas goes back while the device is still up. A finaliser would run too late, and in
    /// no defined order against the graphics device.
    public override void OnShutdown(IApplicationHost host)
    {
        m_blastAtlas?.Release();
        m_cookedResources?.Dispose();
        base.OnShutdown(host);
    }

    // ---- the stage ----

    /// A cell's floor level centre. The grid is row major and centred on the origin, so a
    /// caller adds only its own height offset.
    private static Float3 CellPosition(int index)
    {
        float half = (GridColumns - 1) * 0.5f;
        float column = index % GridColumns;
        float row = index / GridColumns;
        return new Float3((column - half) * CellSpacing, 0.2f, (row - half) * CellSpacing);
    }

    private void BuildStage()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            EntityHandle floor = m_scene.CreateEntity("floor");
            m_scene.SetLocalPosition(floor, new Float3(0.0f, 0.0f, 0.0f));

            ref MeshComponent mesh = ref meshes.Add(floor);
            mesh.Mesh.SetDirect(TrackMesh(Primitives.Plane(80.0f, 80.0f)));
            mesh.SetMaterial(TrackMaterial(MaterialPresets.CreatePbr("floor",
                new Float4(0.20f, 0.22f, 0.26f, 1.0f), 0.0f, 0.8f)));
        }

        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            EntityHandle key = m_scene.CreateEntity("key");
            Transform transform = m_scene.GetLocalTransform(key);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.9f);
            m_scene.SetLocalTransform(key, transform);

            ref LightComponent light = ref lights.Add(key);
            light.Type = LightType.Directional;

            // Cool and dim, so the warm ember point lights still read against it.
            light.Color = new Color(0.6f, 0.7f, 0.95f, 1.0f);
            light.Intensity = 1.0f;
        }
    }

    private void BuildShowcase(IApplicationHost host)
    {
        ParticleEffectComponentManager? emitters =
            m_scene!.GetSystem<ParticleEffectComponentManager>();
        if (emitters == null)
        {
            return;
        }

        Float3 obstacle = CellPosition(6) + new Float3(0.0f, 1.4f, 0.0f);
        const float ObstacleRadius = 1.4f;

        m_fountain = Place(emitters, 0, "fountain", ShowcaseEffects.Fountain);
        BuildMeshCells(emitters);
        m_embers = Place(emitters, 3, "embers", ShowcaseEffects.Embers, entity =>
        {
            ref ParticleEffectComponent component = ref emitters.Edit(entity);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component))
            {
                component.LightIntensity = 14.0f;

                // A smaller range keeps the pools from overlapping into a visible cluster grid.
                component.LightRange = 6.0f;
            }
        });

        m_haze = Place(emitters, 4, "haze", ShowcaseEffects.Haze, null,
            new Float3(0.0f, 0.4f, 0.0f));
        _ = Place(emitters, 5, "trail-sparks", ShowcaseEffects.Trail);
        BuildCollisionCell(emitters, obstacle, ObstacleRadius);

        m_localEmitter = PlaceEntity(emitters, 7, "orbit", ShowcaseEffects.Local);

        _ = Place(emitters, 8, "smoke", ShowcaseEffects.Smoke);
        _ = Place(emitters, 9, "fire", ShowcaseEffects.Fire);
        _ = Place(emitters, 10, "campfire", ShowcaseEffects.Campfire);
        _ = Place(emitters, 11, "fireworks", ShowcaseEffects.Fireworks);
        _ = Place(emitters, 12, "tornado", ShowcaseEffects.Tornado);

        BuildExplosionCell(emitters, host);

        _ = Place(emitters, 14, "magic", ShowcaseEffects.MagicCircle);
        _ = Place(emitters, 15, "fireflies", ShowcaseEffects.Fireflies);

        SetupCookedDemo(emitters);

        // Only the three A/B systems follow the slider. Smoke keeps soft off, for the reason
        // its builder records.
        ApplySoft(m_fountain);
        ApplySoft(m_embers);
        ApplySoft(m_haze);
    }

    /// Two mesh systems side by side with an IDENTICAL simulation: the only difference is the
    /// material, and additive is what routes one of them to the transparent pass.
    private void BuildMeshCells(ParticleEffectComponentManager emitters)
    {
        EntityHandle solid =
            PlaceEntity(emitters, 1, "shards-solid", ShowcaseEffects.MeshShards);
        ref ParticleEffectComponent solidComponent = ref emitters.Edit(solid);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref solidComponent))
        {
            solidComponent.Mesh.SetDirect(TrackMesh(Primitives.Cube(1.0f)));
            solidComponent.Material.SetDirect(TrackMaterial(
                MaterialPresets.CreatePbr("shards-solid",
                    new Float4(0.35f, 0.6f, 0.9f, 1.0f), 0.1f, 0.5f)));
            solidComponent.MeshScale = 0.5f;
        }

        EntityHandle glow = PlaceEntity(emitters, 2, "shards-glow", ShowcaseEffects.MeshShards);
        ref ParticleEffectComponent glowComponent = ref emitters.Edit(glow);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref glowComponent))
        {
            glowComponent.Mesh.SetDirect(TrackMesh(Primitives.Cube(1.0f)));

            Material material = TrackMaterial(MaterialPresets.CreatePbr("shards-glow",
                new Float4(0.4f, 0.8f, 1.0f, 1.0f), 0.0f, 0.4f));
            material.Pipeline.BlendMode = Diligent.Materials.BlendMode.Additive;
            material.Pipeline.DepthMode = Diligent.Materials.DepthMode.ReadOnly;
            glowComponent.Material.SetDirect(material);
            glowComponent.MeshScale = 0.5f;
        }
    }

    private void BuildCollisionCell(ParticleEffectComponentManager emitters, Float3 obstacle,
        float radius)
    {
        ParticleEffect effect = new ParticleEffect();
        m_effects.Add(effect);
        ShowcaseEffects.Collision(effect, obstacle, radius);

        EntityHandle entity = m_scene!.CreateEntity("rain");
        m_scene.SetLocalPosition(entity, CellPosition(6) + new Float3(0.0f, 6.0f, 0.0f));
        _ = emitters.Add(entity);
        emitters.SetEffect(entity, effect);

        // The DRAWN sphere the collider mirrors. Two numbers that have to agree, and a
        // mismatch shows up as rain bouncing off nothing.
        MeshComponentManager? meshes = m_scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            EntityHandle drawn = m_scene.CreateEntity("obstacle");
            m_scene.SetLocalPosition(drawn, obstacle);

            ref MeshComponent mesh = ref meshes.Add(drawn);
            mesh.Mesh.SetDirect(TrackMesh(Primitives.Sphere(radius)));
            mesh.SetMaterial(TrackMaterial(MaterialPresets.CreatePbr("obstacle",
                new Float4(0.7f, 0.7f, 0.72f, 1.0f), 0.1f, 0.4f)));
        }
    }

    /// Two emitters in ONE cell: the textured blast and the untextured debris and shockwave,
    /// burst synced so they read as a single event.
    private void BuildExplosionCell(ParticleEffectComponentManager emitters,
        IApplicationHost host)
    {
        EntityHandle blast =
            PlaceEntity(emitters, 13, "explosion", ShowcaseEffects.ExplosionBlast);

        IDevice? device = host.Graphics?.Raw;
        if (device != null)
        {
            m_blastAtlas = new BlastAtlas(device);
            ref ParticleEffectComponent component = ref emitters.Edit(blast);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component))
            {
                component.Texture = m_blastAtlas.View;
            }
        }

        _ = PlaceEntity(emitters, 13, "explosion-fx", ShowcaseEffects.ExplosionFx);
    }

    private ParticleEffect Place(ParticleEffectComponentManager emitters, int cell, string name,
        Action<ParticleEffect> build, Action<EntityHandle>? tune = null,
        Float3 offset = default)
    {
        ParticleEffect effect = new ParticleEffect();
        m_effects.Add(effect);
        build(effect);

        EntityHandle entity = m_scene!.CreateEntity(name);
        m_scene.SetLocalPosition(entity, CellPosition(cell) + offset);
        _ = emitters.Add(entity);
        emitters.SetEffect(entity, effect);

        // The tune takes the ENTITY rather than the component: a `ref` to a pooled component
        // cannot cross a lambda, where the Beef passed its address.
        tune?.Invoke(entity);
        return effect;
    }

    private EntityHandle PlaceEntity(ParticleEffectComponentManager emitters, int cell,
        string name, Action<ParticleEffect> build)
    {
        ParticleEffect effect = new ParticleEffect();
        m_effects.Add(effect);
        build(effect);

        EntityHandle entity = m_scene!.CreateEntity(name);
        m_scene.SetLocalPosition(entity, CellPosition(cell));
        _ = emitters.Add(entity);
        emitters.SetEffect(entity, effect);
        return entity;
    }

    private StaticMesh TrackMesh(StaticMesh mesh)
    {
        m_meshes.Add(mesh);
        return mesh;
    }

    private Material TrackMaterial(Material material)
    {
        m_materials.Add(material);
        return material;
    }

    /// The authoring pipeline end to end, at startup: author an asset in code, bake it into a
    /// content database, bind the cooked resource back through a manager, and drive a component
    /// from it. An editor would bake offline; doing it here proves the same path.
    private void SetupCookedDemo(ParticleEffectComponentManager emitters)
    {
        ParticlesPipeline.RegisterAll();
        ParticleResources.RegisterAll();
        ParticleModules.RegisterModules();

        string cookedDir = DataPath(CookedOutputDir);
        if (!CreateDirectory(cookedDir) && !DirectoryExists(cookedDir))
        {
            return;
        }

        SerializerFactory serializers = (stream, mode) =>
            new BinarySerializerContext(stream, mode);
        m_cookedMount = new NativeFileSystem(cookedDir);
        m_cookedDatabase = new ContentDatabase(m_cookedMount, serializers, "rasset");

        Instance? instance = m_cookedDatabase.RootGroup.CreateInstance("cooked_demo",
            "Particles.ParticleEffectResource");
        if (instance == null)
        {
            return;
        }

        ParticleEffectAsset asset = new ParticleEffectAsset();
        ShowcaseEffects.Cooked(asset.Effect);

        ParticleEffectAssetBuilder builder = new ParticleEffectAssetBuilder();
        AssetBuildContext context = new AssetBuildContext
        {
            Output = instance,
            Database = m_cookedDatabase,
            Serializers = serializers,
        };
        if (builder.Build(asset, context).IsError)
        {
            return;
        }

        m_cookedResources = new ResourceManager(m_cookedDatabase, null);
        EngineComposition.CreateFactories(m_cookedFactories, new NoResourceServices());
        m_cookedFactories.Register(m_cookedResources);

        ParticleEffectResource? resource =
            m_cookedResources.Bind<ParticleEffectResource>(instance.Id).Get;
        if (resource == null)
        {
            return;
        }

        m_cookedEmitter = m_scene!.CreateEntity("cooked");
        m_scene.SetLocalPosition(m_cookedEmitter, new Float3(0.0f, 0.2f, 34.0f));
        ref ParticleEffectComponent component = ref emitters.Add(m_cookedEmitter);
        emitters.AttachResource(ref component, resource);
        m_haveCooked = true;
    }

    /// Pushes the current soft particle settings onto every system of an effect. A distance of
    /// nought is what disables it.
    private void ApplySoft(ParticleEffect? effect)
    {
        if (effect == null)
        {
            return;
        }

        for (int i = 0; i < effect.SystemCount; ++i)
        {
            ParticleSystem? system = effect.GetSystem(i);
            if (system != null)
            {
                system.SoftParticles = m_softOn;
                system.SoftDistance = m_softDistance;
            }
        }
    }

    /// A floor label under each cell, so every system says what it is without a legend to cross
    /// reference.
    private void LabelCells(IApplicationHost host)
    {
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        DebugDraw draw = render.DebugScene(m_scene!);
        for (int i = 0; i < 16; ++i)
        {
            draw.DrawText3D(CellPosition(i) + new Float3(0.0f, 0.15f, CellSpacing * 0.42f),
                CellNames[i], new Color(0.85f, 0.9f, 1.0f, 1.0f));
        }

        if (m_haveCooked)
        {
            draw.DrawText3D(new Float3(0.0f, 0.3f, 37.0f), "COOKED: asset -> bake -> load",
                new Color(0.4f, 1.0f, 0.9f, 1.0f));
        }
    }

    private void BuildHud()
    {
        ImguiUi.SetNextWindowPos(12.0f, 12.0f);
        if (ImguiUi.Begin("ParticleFX"))
        {
            ParticleSystem? system = m_fountain?.GetSystem(0);
            ImguiUi.Text($"alive: {((system != null) ? system.AliveCount : 0)}");
            ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
                $"fps: {1.0f / MathF.Max(m_frameSmooth, 0.0001f):0}"));

            if (system != null)
            {
                bool emitting = system.Emitter.IsEmitting;
                if (ImguiUi.Checkbox("emit", ref emitting))
                {
                    system.Emitter.IsEmitting = emitting;
                }

                _ = ImguiUi.SliderFloat("rate", ref system.Emitter.SpawnRate, 0.0f, 12000.0f,
                    "%.0f/s");

                // Read at extract, so changing it here is live and all four blend variants are
                // eyeballable without a restart.
                int blend = (int)system.BlendMode;
                if (ImguiUi.Combo("blend", ref blend,
                    ["Alpha", "Additive", "Premultiplied", "Multiply"]))
                {
                    system.BlendMode = (ParticleBlendMode)blend;
                }
            }

            // The slider keeps its value while the checkbox is off, so toggling restores the
            // band rather than resetting it.
            bool changed = ImguiUi.Checkbox("soft particles", ref m_softOn);
            changed |= ImguiUi.SliderFloat("soft dist", ref m_softDistance, 0.0f, 4.0f);
            if (changed)
            {
                ApplySoft(m_fountain);
                ApplySoft(m_embers);
                ApplySoft(m_haze);
            }

            ImguiUi.TextDisabled("WASD and the right button to fly. The grid, row by row:");
            ImguiUi.TextDisabled("fountain / mesh solid / mesh glow / embers");
            ImguiUi.TextDisabled("haze / trail / collision / orbit");
            ImguiUi.TextDisabled("smoke / fire / campfire / fireworks");
            ImguiUi.TextDisabled("tornado / explosion / magic circle / fireflies");
        }

        ImguiUi.End();
    }
}
