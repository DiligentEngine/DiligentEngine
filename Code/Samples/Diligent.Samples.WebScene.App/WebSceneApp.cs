using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.GUI.Resources;
using Diligent.Materials;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Navigation;
using Particles;

namespace Diligent.Samples.WebScene;

/// The FULL RENDERER exercise scene, shared by the desktop and the browser entry.
///
/// ONE procedurally built scene that touches every renderer feature, so `--vulkan`,
/// `--webgpu` and the browser can be compared side by side:
///
///   - an analytic Preetham sky baked to IBL: env cube, SH diffuse, prefiltered specular
///   - a directional sun with cascades, TOGGLEABLE, because local shadows have to survive
///     the sun going off, plus a static spot and an orbiting point, both shadowed
///   - a roughness by metallic sphere grid, a glossy floor for SSR, a spinning cube for TAA
///   - a chrome sphere inside a box reflection probe, which is the parallax probe path
///   - an instanced ring, the per instance addressing path
///   - a projected decal and three sprites, alpha, additive and post tonemap, off one
///     procedural texture
///   - a particle fountain of additive billboards, and spark trails, the ribbon path
///   - debug draw: grid, axes, wire volumes and 3D text, plus an FPS readout on the screen pass
///   - game UI on the engine's GUI in all three tiers: a scene HUD canvas whose button counts
///     its own clicks and so proves pointer routing is CONSUMED there, a billboard nameplate
///     riding the cube, and a passive screen tier badge on the overlay layer
///   - navigation: an inline baked navmesh with six crowd agents crossing and avoiding
///
/// Not exercised: skinning, which needs a skinned asset, and split screen, which Sandbox
/// covers. This scene stays single view on purpose so the browser has the lighter load.
public sealed class WebSceneApp : DefaultApplication
{
    /// Everything the scene borrows and this holds.
    private readonly List<StaticMesh> m_meshes = [];
    private readonly List<Material> m_materials = [];
    private readonly ParticleEffect m_fountain = new ParticleEffect();
    private readonly ParticleEffect m_sparks = new ParticleEffect();
    private readonly List<NavAgent> m_navAgents = [];
    private readonly EntityHandle[] m_sprites =
        [EntityHandle.Invalid, EntityHandle.Invalid, EntityHandle.Invalid];

    private Scene? m_scene;

    private EntityHandle m_cube = EntityHandle.Invalid;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_sun = EntityHandle.Invalid;
    private EntityHandle m_pointLight = EntityHandle.Invalid;
    private EntityHandle m_floor = EntityHandle.Invalid;
    private EntityHandle m_decal = EntityHandle.Invalid;
    private EntityHandle m_probe = EntityHandle.Invalid;
    private EntityHandle m_hudEntity = EntityHandle.Invalid;
    private EntityHandle m_fountainEntity = EntityHandle.Invalid;
    private EntityHandle m_sparksEntity = EntityHandle.Invalid;

    /// The shared procedural texture behind the decal and the sprites. Freed in OnShutdown,
    /// which is what keeps the validation layer quiet at teardown.
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_textureView = TextureViewHandle.Invalid;

    private NavigationZoneResource? m_navZone;

    private FlyCamera m_fly = new FlyCamera();
    private float m_time;
    private float m_fpsSmoothed;
    private readonly bool m_showDebugDraw = true;
    /// The floor's PBR, which the Beef's panel drove live; this scene has no panel, so they
    /// stay at the glossy dielectric the SSR eye test wants.
    private const float FloorMetallic = 0.0f;
    private const float FloorRoughness = 0.12f;

    private GuiDocument? m_hudDocument;
    private GuiDocument? m_plateDocument;
    private GuiDocument? m_badgeDocument;

    /// The badge's tree on the overlay layer, with the reference its push handed over.
    private Diligent.GUI.Node? m_badge;
    private uint m_hudClicks;
    private bool m_hudBound;

    /// One agent's round trip. The crowd re-targets on arrival, so they ping pong across the
    /// field and have to route around the obstacle and past each other.
    private struct NavAgent
    {
        public EntityHandle Entity;
        public Float3 Home;
        public Float3 Away;
        public bool GoingHome;
    }

    public override void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.Configure(host);

        // The plugins this sample links, before the host below reads the registry.
        LinkedPlugins.Link();

        // Particles and navigation are plugins: this process's host enables them for the
        // fountain and the sparks, and for the crowd that walks.
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["particles", "navigation"], new PluginLoadReport());
        }
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // The base wires resource type registration AND the GUI's render bring up. Skip it and
        // the GUI silently never draws.
        base.OnStartup(host);

        Console.WriteLine("WebScene: building the full renderer scene...");
        if (host.Subsystems.GetSubsystem<SceneSubsystem>() == null)
        {
            Console.WriteLine("WebScene: no scene subsystem.");
            return;
        }

        m_scene = PrimaryScenes.CreateScene("web");

        // The exercise scene turns the optional passes ON: it exists to exercise them, and the
        // panel can put any of them back.
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render != null)
        {
            render.SsrEnabled = true;
            render.Exposure = 0.9f;
        }

        BuildEnvironment();

        // Before the decal and sprites, which bind its view.
        BuildTexture(host);
        BuildGeometry();
        BuildLights();
        BuildProbe();
        BuildInstancedRing();
        BuildDecalAndSprites();
        BuildParticles();
        BuildCamera();
        BuildGameUI(host);
        BuildNavigation();

        // Simulation ON so the crowd ticks. The manual animations, the cube spin and the
        // orbiting light, are driven in OnUpdate and are unaffected; there is no physics here.
        m_scene.Start();
        m_scene.SetSimulationEnabled(true);

        Console.WriteLine("WebScene: started. WASD and QE move, hold the right mouse to look.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);
        if (m_scene == null)
        {
            return;
        }

        m_time += deltaTime;

        BindHudButton();

        // The spinning cube: constant motion, so TAA and the velocity buffer are always under
        // load rather than only when the camera moves.
        Transform cubeTransform = m_scene.GetLocalTransform(m_cube);
        cubeTransform.Rotation =
            Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_time)
            * Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), m_time * 0.35f);
        m_scene.SetLocalTransform(m_cube, cubeTransform);

        // The orbiting point light, so the local shadow atlas has something MOVING in it; the
        // spot stays put, which is the cached half of the same path.
        float orbit = m_time * 0.6f;
        m_scene.SetLocalPosition(m_pointLight,
            new Float3(MathF.Cos(orbit) * 4.5f, 2.2f, MathF.Sin(orbit) * 4.5f));

        UpdateCamera(host, deltaTime);
        UpdateNavigation();
        UpdateDebugDraw(host, deltaTime);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        // The aspect follows the window, which on the web is a canvas CSS can resize at any
        // moment, so it is taken from the frame rather than cached at startup.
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

        base.OnRenderWindow(host, ref frame);
    }

    public override void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        IDevice? device = host.Graphics?.Raw;
        if (device != null)
        {
            // The GPU has to finish before the shared texture goes.
            device.WaitIdle();
            if (m_textureView.IsValid)
            {
                device.DestroyTextureView(ref m_textureView);
            }

            if (m_texture.IsValid)
            {
                device.DestroyTexture(ref m_texture);
            }
        }

        if (m_badge != null)
        {
            // DISPOSED rather than released: the port's node counts no references, and
            // Dispose is the deterministic half the Beef's last ReleaseRef gave (see Node).
            host.Subsystems.GetSubsystem<GuiSubsystem>()?.RemoveOverlay(m_badge);
            m_badge.Dispose();
            m_badge = null;
        }

        m_hudDocument = null;
        m_plateDocument = null;
        m_badgeDocument = null;
        m_navZone?.Dispose();

        base.OnShutdown(host);
    }

    // ---- per frame ----

    /// Binds the HUD button once the GUI has built the canvas's tree, which is not until a
    /// frame in. The click counter is the point: it proves the browser's pointer path reaches
    /// the game's GUI and is consumed there rather than falling through.
    private void BindHudButton()
    {
        if (m_hudBound)
        {
            return;
        }

        GuiCanvasComponentManager? canvases = m_scene!.GetSystem<GuiCanvasComponentManager>();
        if (canvases == null)
        {
            return;
        }

        ref readonly GuiCanvasComponent canvas = ref canvases.Get(m_hudEntity);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(in canvas)
            || (canvas.Root == null))
        {
            return;
        }

        if (canvas.Root.FindElement("ws-btn") is not Diligent.GUI.Button button)
        {
            return;
        }

        button.SetOnClick(() =>
        {
            ++m_hudClicks;
            button.Text = $"Clicks: {m_hudClicks}";
            Console.WriteLine("WebScene: HUD button clicked");
        });
        m_hudBound = true;
    }

    private void UpdateCamera(IApplicationHost host, float deltaTime)
    {
        IInputManager? input = host.Shell?.Input;
        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
        }

        Transform transform = m_scene!.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);
    }

    /// Re-targets each agent as it arrives, so they cross the field forever rather than
    /// arriving once and stopping.
    private void UpdateNavigation()
    {
        NavAgentComponentManager? agents = m_scene!.GetSystem<NavAgentComponentManager>();
        if (agents == null)
        {
            return;
        }

        for (int i = 0; i < m_navAgents.Count; ++i)
        {
            NavAgent agent = m_navAgents[i];
            ref NavAgentComponent component = ref agents.Edit(agent.Entity);
            if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component)
                || !component.Finished)
            {
                continue;
            }

            NavAgent updated = agent;
            updated.GoingHome = !agent.GoingHome;
            m_navAgents[i] = updated;

            component.Navigate(updated.GoingHome ? updated.Home : updated.Away);
        }
    }

    /// Immediate mode, so everything here is re-issued every frame.
    ///
    /// The gizmos go through the 3D pass, in the scene's camera; the FPS readout goes through
    /// the SCREEN pass and stays on regardless, so one of each is always exercised.
    private void UpdateDebugDraw(IApplicationHost host, float deltaTime)
    {
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        if (m_showDebugDraw)
        {
            DebugDraw debug = render.DebugScene(m_scene!);
            debug.DrawGrid(new Float3(0.0f, 0.01f, 0.0f), 40.0f, 20,
                new Color(0.25f, 0.25f, 0.30f, 1.0f));
            debug.DrawAxis(Float4x4.Identity(), 2.0f, true);

            // The probe's box and a label, matching BuildProbe exactly, so its coverage and the
            // chrome sphere inside it read at a glance.
            debug.DrawWireBoxCenter(new Float3(4.0f, 1.0f, 2.0f), new Float3(5.0f, 3.5f, 5.0f),
                new Color(0.2f, 0.9f, 1.0f, 1.0f));
            debug.DrawText3D(new Float3(4.0f, 4.7f, 2.0f), "probe",
                new Color(0.2f, 0.9f, 1.0f, 1.0f));

            // The orbiting light's CURRENT position, so the gizmo moves with it.
            debug.DrawWireSphere(m_scene!.GetLocalTransform(m_pointLight).Position, 0.25f,
                new Color(1.0f, 0.8f, 0.2f, 1.0f));
        }

        float instant = (deltaTime > 0.0f) ? (1.0f / deltaTime) : 0.0f;
        m_fpsSmoothed = (m_fpsSmoothed > 0.0f)
            ? ((m_fpsSmoothed * 0.9f) + (instant * 0.1f))
            : instant;
        float milliseconds = (m_fpsSmoothed > 0.0f) ? (1000.0f / m_fpsSmoothed) : 0.0f;
        render.DebugScreen.DrawScreenText(12.0f, 12.0f,
            string.Create(CultureInfo.InvariantCulture,
                $"{(int)(m_fpsSmoothed + 0.5f)} FPS  {milliseconds:0.0} ms"),
            new Color(1.0f, 1.0f, 0.4f, 1.0f), 2.0f);
    }

    // ---- scene building ----

    private void BuildEnvironment()
    {
        EnvironmentSystem? environment = m_scene!.GetSystem<EnvironmentSystem>();
        if (environment == null)
        {
            return;
        }

        // Preetham, so the IBL bake has a real sky behind it rather than a constant.
        environment.Environment.SkyMode = SkyMode.Analytic;
        environment.Environment.Turbidity = 3.0f;
        environment.Environment.AmbientColor = new Color(0.10f, 0.12f, 0.16f, 1.0f);

        // Mostly IBL, a little flat fill.
        environment.Environment.AmbientIntensity = 0.15f;
    }

    private void BuildGeometry()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        // A GLOSSY floor, so SSR has something to reflect into. Metallic and roughness are
        // live from the panel, which is the SSR eye test.
        m_floor = m_scene.CreateEntity("floor");
        m_scene.SetLocalPosition(m_floor, new Float3(0.0f, -0.75f, 0.0f));
        meshes.Add(m_floor).Mesh.SetDirect(Track(Primitives.Plane(30.0f, 30.0f)));
        ApplyFloorMaterial();

        // The roughness by metallic grid: the PBR response as a matrix you can walk along.
        const int Columns = 5;
        const int Rows = 2;
        StaticMesh sphere = Track(Primitives.Sphere(0.6f));
        for (int row = 0; row < Rows; ++row)
        {
            for (int column = 0; column < Columns; ++column)
            {
                EntityHandle entity = m_scene.CreateEntity("web.sphere");
                m_scene.SetLocalPosition(entity,
                    new Float3(-6.0f + (column * 1.5f), 0.0f, -4.0f - (row * 1.5f)));

                float roughness = 0.05f + (0.9f * column / (Columns - 1));
                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(sphere);
                mesh.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
                    new Float4(0.9f, 0.6f, 0.25f, 1.0f), (row == 1) ? 1.0f : 0.0f, roughness)));
            }
        }

        // The spinning cube, for TAA motion.
        m_cube = m_scene.CreateEntity("cube");
        m_scene.SetLocalPosition(m_cube, new Float3(0.0f, 0.6f, 0.0f));
        {
            ref MeshComponent mesh = ref meshes.Add(m_cube);
            mesh.Mesh.SetDirect(Track(Primitives.Cube(1.0f)));
            mesh.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.85f, 0.35f, 0.28f, 1.0f), 0.1f, 0.4f)));
        }

        // A chrome sphere for the probe to reflect, sitting inside its box.
        {
            EntityHandle entity = m_scene.CreateEntity("chrome");
            m_scene.SetLocalPosition(entity, new Float3(4.0f, 0.4f, 2.0f));
            ref MeshComponent mesh = ref meshes.Add(entity);
            mesh.Mesh.SetDirect(Track(Primitives.Sphere(1.1f)));
            mesh.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.95f, 0.95f, 0.97f, 1.0f), 1.0f, 0.05f)));
        }
    }

    private void BuildLights()
    {
        LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        // The sun, with cascades. Toggleable from the panel, because the thing worth catching
        // is local shadows breaking when the sun and its cascades go away.
        m_sun = m_scene.CreateEntity("sun");
        {
            Transform transform = m_scene.GetLocalTransform(m_sun);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.9f)
                * Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 0.5f);
            m_scene.SetLocalTransform(m_sun, transform);

            ref LightComponent light = ref lights.Add(m_sun);
            light.Type = LightType.Directional;
            light.Color = new Color(1.0f, 0.95f, 0.9f, 1.0f);
            light.Intensity = 2.0f;
            light.CastsShadows = true;
        }

        // A static spot over the sphere grid: one cached atlas tile.
        {
            EntityHandle entity = m_scene.CreateEntity("spot");
            Transform transform = m_scene.GetLocalTransform(entity);
            transform.Position = new Float3(-3.0f, 5.0f, -2.0f);
            transform.Rotation = Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -1.2f);
            m_scene.SetLocalTransform(entity, transform);

            ref LightComponent light = ref lights.Add(entity);
            light.Type = LightType.Spot;
            light.Color = new Color(0.4f, 0.75f, 1.0f, 1.0f);
            light.Intensity = 14.0f;
            light.Range = 14.0f;
            light.InnerAngle = 0.45f;
            light.OuterAngle = 0.62f;
            light.CastsShadows = true;
        }

        // The orbiting point: six atlas faces, re-rendered every frame because it moves.
        m_pointLight = m_scene.CreateEntity("pointlight");
        m_scene.SetLocalPosition(m_pointLight, new Float3(4.5f, 2.2f, 0.0f));
        {
            ref LightComponent light = ref lights.Add(m_pointLight);
            light.Type = LightType.Point;
            light.Color = new Color(1.0f, 0.55f, 0.3f, 1.0f);
            light.Intensity = 10.0f;
            light.Range = 9.0f;
            light.CastsShadows = true;
        }
    }

    private void BuildProbe()
    {
        ReflectionProbeComponentManager? probes =
            m_scene!.GetSystem<ReflectionProbeComponentManager>();
        if (probes == null)
        {
            return;
        }

        m_probe = m_scene.CreateEntity("probe");
        m_scene.SetLocalPosition(m_probe, new Float3(4.0f, 1.0f, 2.0f));

        ref ReflectionProbeComponent probe = ref probes.Add(m_probe);
        probe.HalfExtents = new Float3(5.0f, 3.5f, 5.0f);
        probe.Parallax = true;
    }

    /// One entity, 256 instances: the per instance addressing path, which is a different
    /// resolve from 256 separate mesh components.
    private void BuildInstancedRing()
    {
        InstancedMeshComponentManager? instanced =
            m_scene!.GetSystem<InstancedMeshComponentManager>();
        if (instanced == null)
        {
            return;
        }

        EntityHandle ring = m_scene.CreateEntity("ring");
        ref InstancedMeshComponent component = ref instanced.Add(ring);
        component.Mesh.SetDirect(Track(Primitives.Cube(0.3f)));
        component.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
            new Float4(0.3f, 0.8f, 0.5f, 1.0f), 0.2f, 0.5f)));

        const int Count = 256;
        Float4x4[] transforms = new Float4x4[Count];
        for (int i = 0; i < Count; ++i)
        {
            float angle = (float)i / Count * 6.2831853f;
            float radius = 10.0f + (0.8f * MathF.Sin(angle * 9.0f));

            transforms[i] = Float4x4.Identity();
            transforms[i].M[3][0] = MathF.Cos(angle) * radius;
            transforms[i].M[3][1] = -0.4f + (0.5f * MathF.Sin(angle * 5.0f));
            transforms[i].M[3][2] = MathF.Sin(angle) * radius;
        }

        component.SetInstances(transforms);
    }

    private void BuildDecalAndSprites()
    {
        if (!m_textureView.IsValid)
        {
            // The texture failed, so these stay absent rather than bind nothing.
            return;
        }

        DecalComponentManager? decals = m_scene!.GetSystem<DecalComponentManager>();
        if (decals != null)
        {
            m_decal = m_scene.CreateEntity("decal");
            Transform transform = m_scene.GetLocalTransform(m_decal);
            transform.Position = new Float3(-2.5f, -0.2f, 2.5f);

            // A decal projects along its local +Z, so this turns that axis DOWN at the floor.
            // Unrotated it projects horizontally and the angle fade erases it entirely.
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), 1.5707963f);
            m_scene.SetLocalTransform(m_decal, transform);

            ref DecalComponent decal = ref decals.Add(m_decal);
            decal.Texture = m_textureView;
            decal.Size = new Float3(3.0f, 2.0f, 3.0f);
            decal.Color = new Color(1.0f, 0.9f, 0.4f, 0.9f);
        }

        SpriteComponentManager? sprites = m_scene.GetSystem<SpriteComponentManager>();
        if (sprites == null)
        {
            return;
        }

        // One of each blend path, side by side: alpha, additive, and post tonemap.
        Float3 origin = new Float3(-6.5f, 1.4f, 3.5f);
        for (int i = 0; i < 3; ++i)
        {
            m_sprites[i] = m_scene.CreateEntity("sprite");
            m_scene.SetLocalPosition(m_sprites[i],
                origin + new Float3(i * 1.6f, 0.0f, 0.0f));

            ref SpriteComponent sprite = ref sprites.Add(m_sprites[i]);
            sprite.Texture = m_textureView;
            sprite.Size = new Float2(1.2f, 1.2f);
            switch (i)
            {
                case 0:
                    sprite.Tint = new Color(1.0f, 1.0f, 1.0f, 0.9f);
                    break;

                case 1:
                    sprite.Tint = new Color(0.4f, 0.8f, 1.0f, 1.0f);
                    sprite.Blend = SpriteBlend.Additive;
                    break;

                default:
                    sprite.Tint = new Color(1.0f, 0.5f, 0.8f, 1.0f);
                    sprite.PostTonemap = true;
                    break;
            }
        }
    }

    private void BuildParticles()
    {
        ParticleEffectComponentManager? emitters =
            m_scene!.GetSystem<ParticleEffectComponentManager>();
        if (emitters == null)
        {
            return;
        }

        // A modest additive fountain: the billboard path.
        {
            ParticleSystem system = m_fountain.AddSystem(6000);
            system.Name = "fountain";
            system.BlendMode = ParticleBlendMode.Additive;
            system.RenderMode = ParticleRenderMode.Billboard;
            system.Emitter.Mode = EmissionMode.Continuous;
            system.Emitter.SpawnRate = 900.0f;
            system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.15f);
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.2f, 2.2f);
            {
                VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
                velocity.BaseVelocity = new Float3(0.0f, 7.5f, 0.0f);
                velocity.Randomness = new Float3(1.6f, 1.0f, 1.6f);
            }

            system.AddInitializer<SizeInitializer>().Size =
                RangeFloat2.Constant(new Float2(0.16f, 0.16f));
            system.AddInitializer<ColorInitializer>().Color = new RangeColor(
                new Float4(1.0f, 0.6f, 0.2f, 1.0f), new Float4(1.0f, 0.85f, 0.4f, 1.0f));
            system.AddBehavior<GravityBehavior>().Multiplier = 1.2f;
            system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
                ParticleCurveColor.FadeAlpha(new Float4(1.0f, 0.55f, 0.15f, 1.0f), 0.35f);
        }

        m_fountainEntity = m_scene.CreateEntity("fountain");
        m_scene.SetLocalPosition(m_fountainEntity, new Float3(6.5f, -0.6f, -3.5f));
        _ = emitters.Add(m_fountainEntity);
        emitters.SetEffect(m_fountainEntity, m_fountain);

        // Spark trails: the ribbon path, which is a different renderer from the billboards.
        {
            ParticleSystem system = m_sparks.AddSystem(800);
            system.Name = "sparks";
            system.RenderMode = ParticleRenderMode.Trail;
            system.BlendMode = ParticleBlendMode.Additive;
            system.Emitter.Mode = EmissionMode.Continuous;
            system.Emitter.SpawnRate = 24.0f;
            system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.1f);
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.2f, 2.0f);
            {
                VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
                velocity.BaseVelocity = new Float3(0.0f, 6.0f, 0.0f);
                velocity.Randomness = new Float3(4.0f, 2.0f, 4.0f);
            }

            system.AddInitializer<SizeInitializer>().Size =
                RangeFloat2.Constant(new Float2(0.15f, 0.15f));
            system.AddInitializer<ColorInitializer>().Color = new RangeColor(
                new Float4(0.2f, 0.7f, 1.0f, 1.0f), new Float4(0.9f, 0.4f, 1.0f, 1.0f));
            system.AddBehavior<GravityBehavior>().Multiplier = 1.4f;
        }

        m_sparksEntity = m_scene.CreateEntity("sparks");
        m_scene.SetLocalPosition(m_sparksEntity, new Float3(-6.5f, -0.5f, -3.5f));
        _ = emitters.Add(m_sparksEntity);
        emitters.SetEffect(m_sparksEntity, m_sparks);
    }

    private void BuildCamera()
    {
        m_camera = m_scene!.CreateEntity("camera");
        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            ref CameraComponent camera = ref cameras.Add(m_camera);

            // Sixty degrees.
            camera.FovYRadians = 1.04719755f;
            camera.NearZ = 0.1f;
            camera.FarZ = 200.0f;
            camera.ClearColor = new Color(0.05f, 0.06f, 0.09f, 1.0f);
        }

        m_fly.Position = new Float3(0.0f, 2.4f, 9.5f);
        m_fly.Yaw = 0.0f;
        m_fly.Pitch = -0.22f;
        m_fly.MoveSpeed = 5.0f;
        m_fly.FastSpeed = 14.0f;
        m_fly.FocusDistance = 9.0f;

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);
    }

    /// All three tiers of game UI on the engine's GUI, which is three separate overlay paths,
    /// each a document made in code and styled through its markup's inline CSS:
    ///   scene      a HUD canvas whose button counts clicks, so consumption is visible
    ///   billboard  a nameplate riding the spinning cube, distance scaled
    ///   screen     a passive badge on the overlay layer
    private void BuildGameUI(IApplicationHost host)
    {
        m_hudDocument = new GuiDocument
        {
            Markup = """
                <Panel flex-direction="column" align-items="start" padding="12">
                  <Panel flex-direction="column" gap="8" padding="12" width="240"
                         background-color="rgb(28, 32, 40)" border-radius="8">
                    <Label text="WebScene" font-size="18"/>
                    <Label text="WASD/QE move - RMB look" font-size="12"/>
                    <Button id="ws-btn" text="Clicks: 0" width="200" height="36"/>
                  </Panel>
                </Panel>
                """,
        };

        m_hudEntity = m_scene!.CreateEntity("hud");
        GuiCanvasComponentManager? canvases = m_scene.GetSystem<GuiCanvasComponentManager>();
        if (canvases != null)
        {
            canvases.Add(m_hudEntity).Document.SetDirect(m_hudDocument);
        }

        // The nameplate rides the CUBE, which is the thing that moves, so world tracking is
        // obvious rather than something you have to take on trust.
        m_plateDocument = new GuiDocument
        {
            Markup = """
                <Panel padding="4" background-color="rgb(20, 24, 30)" border-radius="4">
                  <Label text="cube" font-size="13"/>
                </Panel>
                """,
        };

        GuiBillboardComponentManager? billboards =
            m_scene.GetSystem<GuiBillboardComponentManager>();
        if (billboards != null)
        {
            ref GuiBillboardComponent plate = ref billboards.Add(m_cube);
            plate.Document.SetDirect(m_plateDocument);
            plate.Offset = new Float3(0.0f, 1.2f, 0.0f);
            plate.ScaleMode = GuiBillboardScale.Distance;
            plate.ReferenceDistance = 12.0f;
        }

        // The screen tier badge sits OUTSIDE any scene, so it survives a scene swap, in the
        // bottom right corner. PASSIVE (pointer-events none on its root): an overlay that takes
        // the pointer is modal, which is right for a menu and would shield the HUD from every
        // click.
        GuiSubsystem? gameGui = host.Subsystems.GetSubsystem<GuiSubsystem>();
        if (gameGui != null)
        {
            m_badgeDocument = new GuiDocument
            {
                Markup = """
                    <Panel pointer-events="none" justify-content="end" align-items="end" padding="12">
                      <Panel padding="6" background-color="rgb(20, 24, 30)" border-radius="6">
                        <Label text="screen tier" font-size="11"/>
                      </Panel>
                    </Panel>
                    """,
            };
            m_badge = gameGui.PushOverlay(m_badgeDocument);
        }
    }

    /// A FRESH material rather than a mutated one: the renderer keys instances by identity and
    /// prunes what nothing references, so replacing it is the clean live tweak.
    private void ApplyFloorMaterial()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        ref MeshComponent floor = ref meshes.Edit(m_floor);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref floor))
        {
            floor.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.28f, 0.29f, 0.33f, 1.0f), FloorMetallic, FloorRoughness)));
        }
    }

    /// One shared procedural texture, a soft ring over a checker, for the decal and the
    /// sprites. Uploaded through a transfer batch rather than a mapped buffer, which is the
    /// path that works identically on every backend.
    private void BuildTexture(IApplicationHost host)
    {
        IDevice? device = host.Graphics?.Raw;
        if (device == null)
        {
            return;
        }

        const uint Size = 64;
        byte[] pixels = new byte[Size * Size * 4];
        for (uint y = 0; y < Size; ++y)
        {
            for (uint x = 0; x < Size; ++x)
            {
                float fx = ((x + 0.5f) / Size) - 0.5f;
                float fy = ((y + 0.5f) / Size) - 0.5f;
                float distance = MathF.Sqrt((fx * fx) + (fy * fy));
                bool check = (((x / 8) + (y / 8)) & 1) != 0;
                float ring = System.Math.Clamp(
                    1.0f - (MathF.Abs(distance - 0.32f) * 12.0f), 0.0f, 1.0f);
                float level = check ? 200.0f : 90.0f;

                int at = (int)(((y * Size) + x) * 4);
                pixels[at + 0] = (byte)MathF.Min(255.0f, level + (ring * 255.0f));
                pixels[at + 1] =
                    (byte)MathF.Min(255.0f, (level * 0.8f) + (ring * 200.0f));
                pixels[at + 2] = (byte)(level / 2.0f);
                pixels[at + 3] = (byte)(System.Math.Clamp(
                    ring + (check ? 0.55f : 0.25f), 0.0f, 1.0f) * 255.0f);
            }
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "webscene.tex",
        };
        if (!device.CreateTexture(textureDesc).TryGetValue(out m_texture))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };
        if (!device.CreateTextureView(m_texture, viewDesc).TryGetValue(
            out TextureViewHandle view))
        {
            return;
        }

        m_textureView = view;

        IQueue queue = device.GetQueue(QueueType.Graphics);
        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = Size * 4,
            RowsPerImage = Size,
        };
        batch.WriteTexture(m_texture, pixels, layout, new Extent3D(Size, Size, 1));
        _ = batch.Submit();
        queue.DestroyTransferBatch(ref batch);
    }

    // ---- navigation ----

    /// Bakes the navmesh INLINE, from the floor minus a central obstacle.
    ///
    /// The obstacle sits under the spinning cube at the origin, so the detour the agents take
    /// reads against something visible rather than against empty floor.
    private void BuildNavigation()
    {
        const float NavFloorY = -0.75f;

        List<Float3> vertices = [];
        List<uint> indices = [];
        AddGroundSoup(vertices, indices, NavFloorY, -13.0f, 13.0f, -13.0f, 13.0f);
        AddBoxSoup(vertices, indices, 0.0f, NavFloorY, 0.0f, 1.6f, 2.5f);

        List<byte> blob = [];
        bool baked = NavigationMeshBuilder.Build(vertices.ToArray(), indices.ToArray(),
            new NavigationBakeParams(), blob).IsOk;

        m_navZone = new NavigationZoneResource();
        if (baked && (blob.Count != 0))
        {
            _ = m_navZone.Mesh.Load(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(blob));
        }

        // The navmesh surface and the agent target lines, so the routing is visible.
        NavigationSceneSystem? navigation = m_scene!.GetSystem<NavigationSceneSystem>();
        if (navigation != null)
        {
            navigation.NavigationSettings.DebugDraw = true;
            navigation.NavigationSettings.DebugDrawPaths = true;
        }

        // The zone entity sits at the origin with an identity transform, so zone local and
        // world are the same thing and the baked blob needs no fixing up.
        NavMeshZoneComponentManager? zones = m_scene.GetSystem<NavMeshZoneComponentManager>();
        if (zones != null)
        {
            EntityHandle zoneEntity = m_scene.CreateEntity("nav-zone");
            ref NavMeshZoneComponent zone = ref zones.Add(zoneEntity);
            zone.Extents = new Float3(14.0f, 4.0f, 14.0f);
            zone.Zone.SetDirect(m_navZone);
        }

        // Six agents in three lanes, running both ways, so they have to avoid each other in
        // the middle as well as route around the obstacle.
        MeshComponentManager? meshes = m_scene.GetSystem<MeshComponentManager>();
        NavAgentComponentManager? agents = m_scene.GetSystem<NavAgentComponentManager>();
        if ((meshes == null) || (agents == null))
        {
            return;
        }

        StaticMesh agentMesh = Track(Primitives.Sphere(0.5f));
        float[] lanes = [-6.0f, 0.0f, 6.0f];
        foreach (float lane in lanes)
        {
            SpawnNavAgent(meshes, agents, agentMesh, new Float3(-11.0f, NavFloorY, lane),
                new Float3(11.0f, NavFloorY, lane));
            SpawnNavAgent(meshes, agents, agentMesh, new Float3(11.0f, NavFloorY, -lane),
                new Float3(-11.0f, NavFloorY, -lane));
        }
    }

    private void SpawnNavAgent(MeshComponentManager meshes, NavAgentComponentManager agents,
        StaticMesh mesh, Float3 home, Float3 away)
    {
        EntityHandle entity = m_scene!.CreateEntity("nav-agent");
        m_scene.SetLocalPosition(entity, home);
        meshes.Add(entity).Mesh.SetDirect(mesh);

        // The defaults are what this wants: radius, speed and MoveEntity.
        _ = agents.Add(entity);

        m_navAgents.Add(new NavAgent
        {
            Entity = entity,
            Home = home,
            Away = away,
            GoingHome = false,
        });
    }

    /// One quad of ground as two triangles, wound so the bake sees it as walkable.
    private static void AddGroundSoup(List<Float3> vertices, List<uint> indices, float y,
        float minX, float maxX, float minZ, float maxZ)
    {
        uint first = (uint)vertices.Count;
        vertices.Add(new Float3(minX, y, minZ));
        vertices.Add(new Float3(maxX, y, minZ));
        vertices.Add(new Float3(maxX, y, maxZ));
        vertices.Add(new Float3(minX, y, maxZ));

        indices.AddRange([first + 0, first + 2, first + 1, first + 0, first + 3, first + 2]);
    }

    /// A box as twelve triangles. The bake carves it out of the ground, which is what makes
    /// the agents route around rather than through.
    private static void AddBoxSoup(List<Float3> vertices, List<uint> indices, float centerX,
        float baseY, float centerZ, float halfWidth, float height)
    {
        uint first = (uint)vertices.Count;
        float minX = centerX - halfWidth;
        float maxX = centerX + halfWidth;
        float minZ = centerZ - halfWidth;
        float maxZ = centerZ + halfWidth;
        float topY = baseY + height;

        vertices.Add(new Float3(minX, baseY, minZ));
        vertices.Add(new Float3(maxX, baseY, minZ));
        vertices.Add(new Float3(maxX, baseY, maxZ));
        vertices.Add(new Float3(minX, baseY, maxZ));
        vertices.Add(new Float3(minX, topY, minZ));
        vertices.Add(new Float3(maxX, topY, minZ));
        vertices.Add(new Float3(maxX, topY, maxZ));
        vertices.Add(new Float3(minX, topY, maxZ));

        uint[] faces =
        [
            // The top, then the four sides, then the bottom.
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            1, 2, 6, 1, 6, 5,
            2, 3, 7, 2, 7, 6,
            3, 0, 4, 3, 4, 7,
            0, 3, 2, 0, 2, 1,
        ];
        foreach (uint index in faces)
        {
            indices.Add(first + index);
        }
    }

    // ---- ownership ----

    private StaticMesh Track(StaticMesh mesh)
    {
        m_meshes.Add(mesh);
        return mesh;
    }

    private Material Track(Material material)
    {
        m_materials.Add(material);
        return material;
    }
}
