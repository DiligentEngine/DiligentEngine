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
using Diligent.Imaging;
using Diligent.Image.IO;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Diligent.Textures.Pipeline;
using Diligent.Textures.Resource;
using Imgui;
using Particles;

namespace Diligent.Samples.Sandbox;

/// The running dev harness: as much of the renderer as will fit in one scene, drawn SPLIT
/// SCREEN through an offscreen target.
///
/// Split screen and offscreen on purpose. Two views prove the multi view path and the per view
/// debug draw; rendering to a sampleable target rather than straight to the swapchain is the
/// shape an editor viewport has, so a regression there shows up here rather than in the editor.
public sealed class SandboxApp : DefaultApplication
{
    private const int GridSide = 16;
    private const float GridSpacing = 0.8f;
    private const float FloorY = 0.0f;
    private const float BoxSize = 2.5f;
    private const float BallRadius = 1.25f;

    private readonly List<EntityHandle> m_cubes = [];
    private readonly List<EntityHandle> m_pointLights = [];
    private readonly List<Float3> m_lightBases = [];

    /// Everything the scene borrows and this holds.
    private readonly List<StaticMesh> m_meshes = [];
    private readonly List<Material> m_materials = [];
    private readonly List<AnimationGraph> m_graphs = [];
    private readonly ParticleEffect m_campfire = new ParticleEffect();

    private readonly ContentStack m_content = new ContentStack();
    private readonly OffscreenTargets m_offscreen = new OffscreenTargets();

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_floorEntity = EntityHandle.Invalid;
    private EntityHandle m_keyLight = EntityHandle.Invalid;
    private EntityHandle m_probeEntity = EntityHandle.Invalid;
    private EntityHandle m_graphCharacter = EntityHandle.Invalid;
    private EntityHandle m_campfireEntity = EntityHandle.Invalid;

    private Texture? m_logo;
    private CutoutTexture? m_cutout;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private InputRouter? m_router;
    private InputSurface? m_surfaceLeft;
    private InputSurface? m_surfaceRight;

    private FlyCamera m_flyLeft = new FlyCamera();
    private FlyCamera m_flyRight = new FlyCamera();

    private float m_floorMetallic;
    private float m_floorRoughness = 0.45f;
    private float m_keyPitch = -1.05f;
    private float m_keyYaw = 0.35f;
    private float m_angle;
    private float m_fpsSmoothed;
    private bool m_showDebugDraw = true;

    /// Uncapped, so the readout is the real cost rather than the display's refresh.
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

        m_scene = PrimaryScenes.CreateScene("sandbox");
        m_flyLeft.Position = new Float3(-6.0f, 21.0f, 30.0f);
        m_flyLeft.Pitch = -0.45f;
        m_flyRight.Position = new Float3(6.0f, 21.0f, 30.0f);
        m_flyRight.Pitch = -0.45f;

        ApplyEnvironment();
        LoadSkySources(host);
        BuildCamera();
        BuildProps(host);
        BuildLights();
        BuildProbes();
        LoadContent(host);
        BuildParticleDemo();

        Console.WriteLine(
            "Sandbox: split screen, so click a half to fly its camera. The right");
        Console.WriteLine("button looks in the hovered half. G cycles the character's graph.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        if (m_overlay != null)
        {
            m_overlay.NewFrame(host.Shell?.Input, deltaTime);
            BuildDebugUI(host.Subsystems.GetSubsystem<RenderSubsystem>());
        }

        IInputManager? input = host.Shell?.Input;
        IWindow? window = host.Shell?.MainWindow;
        if ((input != null) && (window != null))
        {
            UpdateInputRouting(input, window);
        }

        // Each camera is driven by its SURFACE's gated devices, so it only moves while the
        // pointer is over that half.
        if (m_surfaceLeft != null)
        {
            m_flyLeft.Update(m_surfaceLeft.Keyboard, m_surfaceLeft.Mouse, deltaTime);
        }

        if (m_surfaceRight != null)
        {
            m_flyRight.Update(m_surfaceRight.Keyboard, m_surfaceRight.Mouse, deltaTime);
        }

        // The global keys still read the raw keyboard: they belong to the application rather
        // than to either viewport.
        if ((input != null) && !HandleKeys(host, input.Keyboard))
        {
            return;
        }

        if (m_scene == null)
        {
            return;
        }

        AnimateScene(deltaTime);
        DrawDebug(host, deltaTime);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        GraphicsDevice? graphics = host.Graphics;
        if ((m_scene == null) || (render == null) || !render.IsReady || (graphics?.Raw == null)
            || (frame.Encoder == null) || !frame.Backbuffer.IsValid || (frame.Window == null)
            || (frame.Window.Swap == null))
        {
            return;
        }

        IDevice device = graphics.Raw;
        TextureFormat format = frame.Window.Swap.Format;
        uint slot = (frame.FrameIndex < OffscreenTargets.Slots) ? frame.FrameIndex : 0;
        if (!m_offscreen.Ensure(device, format, frame.Width, frame.Height, slot))
        {
            return;
        }

        TextureHandle target = m_offscreen.Texture(slot);
        TextureViewHandle targetView = m_offscreen.View(slot);

        uint halfWidth = frame.Width / 2;
        float aspect = (float)halfWidth / frame.Height;

        CameraOverride left = new CameraOverride
        {
            Camera = MakeCamera(m_flyLeft, aspect),
            ClearColor = new Color(0.02f, 0.02f, 0.03f, 1.0f),
        };

        CameraOverride right = new CameraOverride
        {
            Camera = MakeCamera(m_flyRight, aspect),
            ClearColor = new Color(0.02f, 0.02f, 0.03f, 1.0f),
        };

        // Both views draw into the SAME offscreen texture, each into its own viewport slice.
        // The graph leaves it in CopySrc, which the blit then reads.
        TargetState state = new TargetState(target, m_offscreen.State(slot),
            ResourceState.CopySrc);
        render.BeginRendering(frame.Encoder, frame.FrameIndex);
        render.RenderScene(m_scene, targetView, format, frame.Width, frame.Height,
            new ViewportRect(0, 0, halfWidth, frame.Height), left, state);
        render.RenderScene(m_scene, targetView, format, frame.Width, frame.Height,
            new ViewportRect((int)halfWidth, 0, frame.Width - halfWidth, frame.Height), right,
            state);
        render.EndRendering();
        m_offscreen.SetState(slot, ResourceState.CopySrc);

        frame.Encoder.TransitionTexture(frame.Backbuffer, ResourceState.RenderTarget,
            ResourceState.CopyDst);
        frame.Encoder.Blit(target, frame.Backbuffer);
        frame.Encoder.TransitionTexture(frame.Backbuffer, ResourceState.CopyDst,
            ResourceState.RenderTarget);

        // The window overlays (the debug panel among them) over the scene: the backbuffer is a
        // render target again, and they load and draw over it.
        render.RenderOverlays(frame.Encoder, frame.BackbufferView, format, frame.Width,
            frame.Height, frame.FrameIndex, frame.BackbufferAlternateView, default,
            frame.PreRotation);

        // The screenshot copy, off the finished backbuffer.
        FinishFrame(host, ref frame);
    }

    public override void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        IDevice? device = host.Graphics?.Raw;
        if (device != null)
        {
            // The GPU has to be done before any of this goes back.
            device.WaitIdle();
            m_offscreen.Release(device);
            m_cutout?.Release();
        }

        base.OnShutdown(host);
        m_router?.Dispose();
        m_content.Dispose();
        Console.WriteLine("Sandbox: shutting down.");
    }

    private static ViewCamera MakeCamera(FlyCamera fly, float aspect) => new ViewCamera
    {
        View = Float4x4.LookAtRH(fly.Position, fly.Position + fly.Forward,
            new Float3(0.0f, 1.0f, 0.0f)),
        Projection = Float4x4.PerspectiveFovRH(1.0472f, aspect, 0.1f, 1000.0f),
        Position = fly.Position,
        FarZ = 1000.0f,
    };

    private bool HandleKeys(IApplicationHost host, IKeyboard keyboard)
    {
        if (keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
            return false;
        }

        if (keyboard.IsKeyPressed(KeyCode.G))
        {
            FireGraphNext();
        }

        if (keyboard.IsKeyPressed(KeyCode.F5))
        {
            CycleSkyMode();
        }

        if (keyboard.IsKeyPressed(KeyCode.F6))
        {
            ToggleProbeParallax();
        }

        return true;
    }

    // ---- the scene ----

    private void ApplyEnvironment()
    {
        EnvironmentSystem? environments = m_scene!.GetSystem<EnvironmentSystem>();
        if (environments == null)
        {
            return;
        }

        EnvironmentSettings settings = environments.Environment;

        // The flat fallback, with IBL off.
        settings.AmbientColor = new Color(0.12f, 0.16f, 0.28f, 1.0f);
        settings.AmbientIntensity = 0.35f;
        settings.SkyMode = SkyMode.Procedural;

        // A dimmer sky, so the IBL ambient is not washed out.
        settings.SkyIntensity = 0.7f;
        settings.SkyHorizon = new Color(0.62f, 0.70f, 0.85f, 1.0f);
        settings.SkyZenith = new Color(0.18f, 0.34f, 0.68f, 1.0f);
        settings.SkyGround = new Color(0.28f, 0.26f, 0.24f, 1.0f);
        settings.SunIntensity = 1.0f;
    }

    /// Loads the two textured sky sources up front so F5 can cycle onto them. Either one
    /// missing simply leaves that mode showing nothing.
    private static void LoadSkySources(IApplicationHost host)
    {
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        // Under one, because the procedural sky and its IBL are bright enough that the tone
        // mapper washes out at the default.
        render.Exposure = 0.5f;

        if (SampleContent.FindFile(SandboxPaths.HdrSky, out string hdrPath))
        {
            Imaging.Image image = new Imaging.Image();
            if (ImageIO.LoadImage(hdrPath, image).IsOk
                && (image.Format == PixelFormat.RGBA32F))
            {
                Span<byte> pixels = image.PixelData;
                Span<float> floats =
                    System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(pixels);
                render.SetSkyEquirect(image.Width, image.Height, floats);
                Console.WriteLine(
                    $"Sandbox: loaded the HDR sky {image.Width}x{image.Height}");
            }
            else
            {
                Console.WriteLine($"Sandbox: could not read the HDR sky at {hdrPath}");
            }
        }

        // One face names the set: the rest are detected from its naming rather than listed.
        if (!SampleContent.FindFile(SandboxPaths.CubemapFace, out string facePath))
        {
            return;
        }

        List<string> faces = [];
        if (CubemapFaces.Detect(facePath, faces).IsError || (faces.Count != 6))
        {
            return;
        }

        List<byte> cube = [];
        if (TextureImporter.LoadCubemap(faces, cube, out uint faceSize).IsOk)
        {
            render.SetSkyCubemap(faceSize,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cube));
            Console.WriteLine($"Sandbox: loaded the cubemap sky {faceSize}x{faceSize} x6");
        }
    }

    private void BuildCamera()
    {
        m_camera = m_scene!.CreateEntity("camera");
        m_scene.SetLocalPosition(m_camera, new Float3(0.0f, 21.0f, 30.0f));

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Rotation = Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -0.48f);
        m_scene.SetLocalTransform(m_camera, transform);

        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            cameras.Add(m_camera).ClearColor = new Color(0.02f, 0.02f, 0.03f, 1.0f);
        }
    }

    private void BuildProps(IApplicationHost host)
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        m_floorEntity = m_scene.CreateEntity("floor");
        m_scene.SetLocalPosition(m_floorEntity, new Float3(0.0f, 0.0f, 0.0f));
        meshes.Add(m_floorEntity).Mesh.SetDirect(Track(Primitives.Plane(120.0f, 120.0f)));
        ApplyFloorMaterial();

        StaticMesh cube = Track(Primitives.Cube(0.35f));
        BuildGrid(meshes, cube, -8.0f, true);
        BuildGrid(meshes, cube, 8.0f, false);

        // A row resting EXACTLY on the floor: the grids float, so without these there is
        // nothing to judge shadow contact against.
        {
            StaticMesh boxMesh = Track(Primitives.Cube(BoxSize));
            Material material = Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.85f, 0.55f, 0.2f, 1.0f), 0.0f, 0.5f));
            for (int k = 0; k < 4; ++k)
            {
                EntityHandle entity = m_scene.CreateEntity("floorBox");
                m_scene.SetLocalPosition(entity,
                    new Float3(-7.5f + (5.0f * k), FloorY + (BoxSize * 0.5f), 10.0f));
                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(boxMesh);
                mesh.SetMaterial(material);
            }
        }

        StaticMesh ball = Track(Primitives.Sphere(BallRadius, 24, 12));

        // Fully metallic with roughness climbing across the row, so the probe reflection goes
        // from mirror sharp to blurry: the GGX prefilter, as a row you can walk along.
        for (int k = 0; k < 4; ++k)
        {
            Material material = Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.90f, 0.90f, 0.92f, 1.0f), 1.0f, 0.05f + (0.18f * k)));
            EntityHandle entity = m_scene.CreateEntity("floorBall");
            m_scene.SetLocalPosition(entity,
                new Float3(-7.5f + (5.0f * k), FloorY + BallRadius, 16.0f));
            ref MeshComponent mesh = ref meshes.Add(entity);
            mesh.Mesh.SetDirect(ball);
            mesh.SetMaterial(material);
        }

        // Alpha blended: routed to the transparent category, sorted back to front, depth
        // tested without writing. Well off to the left so they do not sit inside the probe box.
        {
            Material glass = Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.35f, 0.6f, 0.95f, 0.4f), 0.0f, 0.12f));
            glass.Pipeline.BlendMode = Diligent.Materials.BlendMode.AlphaBlend;
            glass.Pipeline.DepthMode = Diligent.Materials.DepthMode.ReadOnly;
            for (int k = 0; k < 3; ++k)
            {
                EntityHandle entity = m_scene.CreateEntity("glassBall");
                m_scene.SetLocalPosition(entity,
                    new Float3(-26.0f, FloorY + 6.0f + (3.0f * k), 16.0f));
                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(ball);
                mesh.SetMaterial(glass);
            }
        }

        BuildMaskedBalls(host, meshes, ball);
    }

    /// Alpha tested against a cutout texture, so the spheres render with real holes rather than
    /// merely looking see through.
    private void BuildMaskedBalls(IApplicationHost host, MeshComponentManager meshes,
        StaticMesh ball)
    {
        IDevice? device = host.Graphics?.Raw;
        if (device == null)
        {
            return;
        }

        m_cutout = new CutoutTexture(device);
        if (!m_cutout.View.IsValid)
        {
            return;
        }

        Material material = Track(MaterialPresets.CreatePbr("lit",
            new Float4(0.95f, 0.8f, 0.3f, 1.0f), 0.0f, 0.45f));
        material.Pipeline.BlendMode = Diligent.Materials.BlendMode.Masked;
        material.SetDefaultTexture("AlbedoMap", m_cutout.View);

        for (int k = 0; k < 3; ++k)
        {
            EntityHandle entity = m_scene!.CreateEntity("maskedBall");
            m_scene.SetLocalPosition(entity,
                new Float3(-5.0f + (5.0f * k), FloorY + 3.5f, 24.0f));
            ref MeshComponent mesh = ref meshes.Add(entity);
            mesh.Mesh.SetDirect(ball);
            mesh.SetMaterial(material);
        }
    }

    private void BuildLights()
    {
        LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        m_keyLight = m_scene.CreateEntity("keyLight");
        ApplyKeyLightDirection();
        {
            ref LightComponent light = ref lights.Add(m_keyLight);
            light.Type = LightType.Directional;
            light.Color = new Color(0.4f, 0.5f, 0.7f, 1.0f);
            light.Intensity = 0.5f;
            light.CastsShadows = true;
        }

        // A FIELD of point lights over the floor: the clustered culling demo. A fragment only
        // evaluates the lights in its froxel, which is what makes eighteen of them cheap.
        const int Columns = 6;
        const int Rows = 3;
        for (int j = 0; j < Rows; ++j)
        {
            for (int i = 0; i < Columns; ++i)
            {
                float fi = (float)i / (Columns - 1);
                float fj = (float)j / (Rows - 1);
                Float3 position =
                    new Float3(-15.0f + (30.0f * fi), 5.5f, -2.0f + (16.0f * fj));

                EntityHandle entity = m_scene.CreateEntity("pointLight");
                m_scene.SetLocalPosition(entity, position);

                ref LightComponent light = ref lights.Add(entity);
                light.Type = LightType.Point;
                light.Color = new Color(0.4f + (0.6f * fi), 0.4f + (0.6f * fj),
                    1.0f - (0.6f * fi), 1.0f);
                light.Intensity = 14.0f;
                light.Range = 8.0f;

                m_pointLights.Add(entity);
                m_lightBases.Add(position);
            }
        }

        // A spot overhead, aimed down between the box and sphere rows: its cone casts sharp
        // shadows into the local atlas, which is a different path from the directional
        // cascades.
        {
            EntityHandle entity = m_scene.CreateEntity("spotLight");
            m_scene.SetLocalPosition(entity, new Float3(0.0f, 14.0f, 13.0f));
            Transform transform = m_scene.GetLocalTransform(entity);
            transform.Rotation = Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -1.5f);
            m_scene.SetLocalTransform(entity, transform);

            ref LightComponent light = ref lights.Add(entity);
            light.Type = LightType.Spot;

            // Warm, against the blue key.
            light.Color = new Color(1.0f, 0.92f, 0.78f, 1.0f);
            light.Intensity = 120.0f;
            light.Range = 30.0f;
            light.InnerAngle = 0.55f;
            light.OuterAngle = 0.75f;
            light.CastsShadows = true;

            // A static scene, so the atlas layer is cached.
            light.ShadowUpdate = ShadowUpdateMode.Static;
        }

        // A shadow casting POINT light among the props: six atlas faces casting radially.
        {
            EntityHandle entity = m_scene.CreateEntity("shadowPoint");
            m_scene.SetLocalPosition(entity, new Float3(4.0f, 5.0f, 13.0f));

            ref LightComponent light = ref lights.Add(entity);
            light.Type = LightType.Point;
            light.Color = new Color(0.5f, 1.0f, 0.6f, 1.0f);
            light.Intensity = 28.0f;
            light.Range = 16.0f;
            light.CastsShadows = true;
        }
    }

    /// TWO probes with an overlap between them. Each captures from its own centre, so their
    /// reflections differ, and a fragment in the overlap blends them by influence.
    private void BuildProbes()
    {
        ReflectionProbeComponentManager? probes =
            m_scene!.GetSystem<ReflectionProbeComponentManager>();
        if (probes == null)
        {
            return;
        }

        m_probeEntity = m_scene.CreateEntity("reflectionProbeL");
        m_scene.SetLocalPosition(m_probeEntity, new Float3(-8.0f, 6.0f, 16.0f));
        {
            ref ReflectionProbeComponent probe = ref probes.Add(m_probeEntity);
            probe.HalfExtents = new Float3(12.0f, 12.0f, 14.0f);
            probe.BlendDistance = 4.0f;
            probe.Update = ProbeUpdateMode.Realtime;
        }

        EntityHandle right = m_scene.CreateEntity("reflectionProbeR");
        m_scene.SetLocalPosition(right, new Float3(8.0f, 6.0f, 16.0f));
        {
            ref ReflectionProbeComponent probe = ref probes.Add(right);
            probe.HalfExtents = new Float3(12.0f, 12.0f, 14.0f);
            probe.BlendDistance = 4.0f;
            probe.Update = ProbeUpdateMode.Realtime;
        }
    }

    /// Two cube grids that spin every frame. The left shares ONE material, so it collapses into
    /// a single instanced draw with the per instance colour supplying each hue; the right gives
    /// every cube its own, which is what trips the parallel emit path.
    private void BuildGrid(MeshComponentManager meshes, StaticMesh cube, float originX,
        bool instanced)
    {
        Material? shared = instanced
            ? Track(MaterialPresets.CreatePbr("lit", new Float4(1.0f, 1.0f, 1.0f, 1.0f), 0.0f,
                0.4f))
            : null;

        for (int y = 0; y < GridSide; ++y)
        {
            for (int x = 0; x < GridSide; ++x)
            {
                EntityHandle entity = m_scene!.CreateEntity("cube");
                float fx = x - ((GridSide - 1) * 0.5f);
                float fy = y - ((GridSide - 1) * 0.5f);
                m_scene.SetLocalPosition(entity, new Float3(originX + (fx * GridSpacing),
                    (fy * GridSpacing) + 7.0f, 0.0f));

                Float4 baseColor = new Float4((float)x / (GridSide - 1),
                    (float)y / (GridSide - 1), 0.6f, 1.0f);

                ref MeshComponent mesh = ref meshes.Add(entity);
                mesh.Mesh.SetDirect(cube);
                if (instanced)
                {
                    mesh.SetMaterial(shared!);
                    mesh.Color = new Color(baseColor.X, baseColor.Y, baseColor.Z, 1.0f);
                }
                else
                {
                    // Roughness sweeps across X and the top half is metallic, so one grid
                    // covers the whole PBR matrix.
                    float roughness = 0.05f + (0.95f * x / (GridSide - 1));
                    float metallic = (y >= (GridSide / 2)) ? 1.0f : 0.0f;
                    mesh.SetMaterial(Track(MaterialPresets.CreatePbr("lit", baseColor, metallic,
                        roughness)));
                    mesh.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
                }

                m_cubes.Add(entity);
            }
        }
    }

    /// A campfire with spark trails, sharing the frame with meshes, shadows, occlusion and
    /// probes. The dedicated showcase runs particles alone; this is where a regression that
    /// only appears in the MIX shows up.
    private void BuildParticleDemo()
    {
        ParticleEffectComponentManager? emitters =
            m_scene!.GetSystem<ParticleEffectComponentManager>();
        if (emitters == null)
        {
            return;
        }

        {
            ParticleSystem system = m_campfire.AddSystem(5000);
            system.Name = "campfire";
            system.BlendMode = ParticleBlendMode.Additive;
            system.RenderMode = ParticleRenderMode.Billboard;
            system.Emitter.Mode = EmissionMode.Continuous;
            system.Emitter.SpawnRate = 700.0f;
            system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.35f);
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.9f, 1.8f);
            {
                VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
                velocity.BaseVelocity = new Float3(0.0f, 3.2f, 0.0f);
                velocity.Randomness = new Float3(0.8f, 0.8f, 0.8f);
            }

            system.AddInitializer<SizeInitializer>().Size =
                RangeFloat2.Constant(new Float2(0.5f, 0.5f));
            system.AddInitializer<ColorInitializer>().Color = new RangeColor(
                new Float4(1.0f, 0.55f, 0.15f, 1.0f), new Float4(1.0f, 0.8f, 0.35f, 1.0f));
            system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
                ParticleCurveColor.FadeAlpha(new Float4(1.0f, 0.45f, 0.1f, 1.0f), 0.3f);

            // An eased size, both axes.
            system.AddBehavior<SizeOverLifetimeBehavior>().Size =
                ParticleCurveFloat.Ease(0.55f, 0.08f);
        }

        {
            ParticleSystem system = m_campfire.AddSystem(600);
            system.Name = "campfire-sparks";
            system.RenderMode = ParticleRenderMode.Trail;
            system.BlendMode = ParticleBlendMode.Additive;
            system.Emitter.Mode = EmissionMode.Continuous;
            system.Emitter.SpawnRate = 16.0f;
            system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(0.2f);
            system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.8f);
            {
                VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
                velocity.BaseVelocity = new Float3(0.0f, 5.0f, 0.0f);
                velocity.Randomness = new Float3(2.5f, 1.5f, 2.5f);
            }

            system.AddInitializer<SizeInitializer>().Size =
                RangeFloat2.Constant(new Float2(0.12f, 0.12f));
            system.AddInitializer<ColorInitializer>().Color = new RangeColor(
                new Float4(1.0f, 0.7f, 0.2f, 1.0f), new Float4(1.0f, 0.45f, 0.1f, 1.0f));
            system.AddBehavior<GravityBehavior>().Multiplier = 0.9f;
        }

        m_campfireEntity = m_scene.CreateEntity("campfire");
        m_scene.SetLocalPosition(m_campfireEntity, new Float3(-10.0f, 0.2f, 8.0f));
        _ = emitters.Add(m_campfireEntity);
        emitters.SetEffect(m_campfireEntity, m_campfire);
    }

    // ---- the cooked content ----

    private void LoadContent(IApplicationHost host)
    {
        IDevice? device = host.Graphics?.Raw;
        if (!m_content.Open(DataPath(SandboxPaths.OutputDir), device))
        {
            return;
        }

        if (SampleContent.FindDirectory(SandboxPaths.ModelDir, out string modelDir))
        {
            SpawnModel("Duck", $"{modelDir}/Duck/glTF/Duck.gltf", new Float3(-5.0f, 3.0f, 6.0f));
            SpawnModel("Fox", $"{modelDir}/Fox/glTF/Fox.gltf", new Float3(5.0f, 0.0f, 6.0f));

            // The character runs off a GRAPH rather than one clip, so G cross fades it to the
            // next state instead of merely restarting it.
            SpawnModel("Char", $"{modelDir}/QuaterniusCharacter/glTF/Character.gltf",
                new Float3(0.0f, 0.0f, 12.0f), true);
        }
        else
        {
            Console.WriteLine($"Sandbox: no models at {SandboxPaths.ModelDir}");
        }

        if (SampleContent.FindDirectory(SandboxPaths.ImageDir, out string imageDir))
        {
            m_logo = m_content.CookTexture("logo.tex", imageDir, SandboxPaths.LogoImage);
        }

        SpawnSpriteDemo();
        SpawnDecalDemo();
    }

    private void SpawnModel(string prefix, string path, Float3 position, bool useGraph = false)
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !m_content.IsOpen)
        {
            return;
        }

        ModelResource? model = m_content.CookModel(prefix, path);
        if (model == null)
        {
            return;
        }

        // Models come in wildly different unit scales (the Duck is about a hundred units, the
        // Fox a hundred and fifty), so the root scales the largest extent to a target size.
        const float TargetSize = 6.0f;
        Float3 extent = model.BoundsMax - model.BoundsMin;
        float largest = MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        float fit = (largest > 0.0001f) ? (TargetSize / largest) : 1.0f;

        EntityHandle root = m_scene.CreateEntity(prefix);
        Transform rootTransform = new Transform
        {
            Position = position,
            Scale = new Float3(fit, fit, fit),
        };
        m_scene.SetLocalTransform(root, rootTransform);

        List<int> slots = [];
        List<Material?> materials = [];
        List<EntityHandle> entities = [];
        List<EntityHandle> skinned = [];

        foreach (ModelNode node in model.Nodes)
        {
            EntityHandle entity = m_scene.CreateEntity(node.Name);
            m_scene.SetLocalTransform(entity, node.LocalTransform);
            entities.Add(entity);
        }

        for (int i = 0; i < model.Nodes.Count; ++i)
        {
            ModelNode node = model.Nodes[i];
            m_scene.SetParent(entities[i],
                ((node.ParentIndex >= 0) && (node.ParentIndex < entities.Count))
                    ? entities[node.ParentIndex]
                    : root);

            if ((node.MeshIndex < 0) || (node.MeshIndex >= model.Meshes.Count))
            {
                continue;
            }

            StaticMesh? mesh = model.Mesh(node.MeshIndex);
            if (mesh == null)
            {
                continue;
            }

            ref MeshComponent component = ref meshes.Add(entities[i]);
            component.Mesh.SetDirect(mesh);
            component.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

            // The mesh's own material list, its slots: a submesh indexes it by its own material
            // index, and slot zero covers anything out of range.
            model.MeshMaterialIndices(node.MeshIndex, slots);
            materials.Clear();
            foreach (int slot in slots)
            {
                materials.Add(((slot >= 0) && (slot < model.Materials.Count))
                    ? model.Materials[slot].Get
                    : null);
            }

            component.SetMaterials(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(materials)!);
            if (model.MeshSkinned[node.MeshIndex])
            {
                skinned.Add(entities[i]);
            }
        }

        AttachBoneRiders(model, entities);
        AttachAnimation(model, root, skinned, useGraph);
    }

    /// An unskinned mesh under a bone (a weapon in a hand) follows that bone: one attachment on
    /// the nearest bone node above it, its children riding along.
    private void AttachBoneRiders(ModelResource model, List<EntityHandle> entities)
    {
        Skeleton? skeleton = model.Skeleton.Get;
        BoneAttachmentComponentManager? attachments =
            m_scene!.GetSystem<BoneAttachmentComponentManager>();
        if ((skeleton == null) || (attachments == null))
        {
            return;
        }

        for (int i = 0; i < model.Nodes.Count; ++i)
        {
            int meshIndex = model.Nodes[i].MeshIndex;
            if ((meshIndex < 0) || (meshIndex >= model.Meshes.Count)
                || (model.Mesh(meshIndex) == null) || model.MeshSkinned[meshIndex])
            {
                continue;
            }

            int bone = ModelPlacement.RigidMeshBone(model.Nodes, i,
                name => skeleton.FindBone(name) >= 0);
            if ((bone < 0) || !System.Runtime.CompilerServices.Unsafe.IsNullRef(
                in attachments.Get(entities[bone])))
            {
                continue;
            }

            attachments.Add(entities[bone]).Bone = model.Nodes[bone].Name;
        }
    }

    private void AttachAnimation(ModelResource model, EntityHandle root,
        List<EntityHandle> skinned, bool useGraph)
    {
        // A skinned model: the root feeds its skinned meshes, playing the first clip when there
        // is one, else holding the rest pose (a skinned mesh fed nothing draws its raw
        // vertices).
        if ((model.Skeleton.Get == null) || (skinned.Count == 0))
        {
            return;
        }

        AnimationClip? clip = (model.Animations.Count == 0) ? null : model.Animations[0].Get;

        if (useGraph && (clip != null))
        {
            AnimationGraphComponentManager? graphs =
                m_scene!.GetSystem<AnimationGraphComponentManager>();
            if (graphs == null)
            {
                return;
            }

            AnimationGraph? graph = ClipCyclerGraph.Build(model);
            if (graph == null)
            {
                return;
            }

            m_graphs.Add(graph);

            ref AnimationGraphComponent component = ref graphs.Add(root);
            component.Skeleton.SetDirect(model.Skeleton.Get);
            component.Graph.SetDirect(graph);
            component.MeshEntities ??= [];
            foreach (EntityHandle entity in skinned)
            {
                component.MeshEntities.Add(new EntityRef(m_scene.GetEntityId(entity)));
            }

            m_graphCharacter = root;
            return;
        }

        SkeletalAnimationComponentManager? animations =
            m_scene!.GetSystem<SkeletalAnimationComponentManager>();
        if (animations == null)
        {
            return;
        }

        ref SkeletalAnimationComponent player = ref animations.Add(root);
        player.Skeleton.SetDirect(model.Skeleton.Get);
        if (clip != null)
        {
            player.Clip.SetDirect(clip);
        }

        player.MeshEntities ??= [];
        foreach (EntityHandle entity in skinned)
        {
            player.MeshEntities.Add(new EntityRef(m_scene.GetEntityId(entity)));
        }
    }

    /// One billboard per orientation and blend combination, in a row above the grids, so the
    /// modes are comparable by flying round them.
    private void SpawnSpriteDemo()
    {
        if ((m_logo == null) || !m_logo.View.IsValid)
        {
            return;
        }

        SpriteComponentManager? sprites = m_scene!.GetSystem<SpriteComponentManager>();
        if (sprites == null)
        {
            return;
        }

        string[] names =
            ["spriteFace", "spriteFaceY", "spriteWorld", "spriteAdd", "spriteTint"];
        SpriteOrientation[] orientations =
        [
            SpriteOrientation.CameraFacing, SpriteOrientation.CameraFacingY,
            SpriteOrientation.WorldAligned, SpriteOrientation.CameraFacing,
            SpriteOrientation.CameraFacing,
        ];
        bool[] additive = [false, false, false, true, false];
        Color[] tints =
        [
            new Color(1.0f, 1.0f, 1.0f, 1.0f), new Color(1.0f, 1.0f, 1.0f, 1.0f),
            new Color(1.0f, 1.0f, 1.0f, 1.0f),

            // An HDR tint, so the glow reads over the bright scene.
            new Color(2.6f, 2.2f, 1.4f, 1.0f),
            new Color(0.4f, 0.9f, 1.0f, 1.0f),
        ];

        const float Spacing = 4.5f;
        float x0 = -0.5f * Spacing * (names.Length - 1);
        for (int i = 0; i < names.Length; ++i)
        {
            EntityHandle entity = m_scene.CreateEntity(names[i]);
            ref SpriteComponent sprite = ref sprites.Add(entity);
            sprite.Texture = m_logo.View;
            sprite.Size = new Float2(3.0f, 3.0f);
            sprite.Tint = tints[i];
            sprite.Orientation = orientations[i];
            sprite.Blend = additive[i] ? SpriteBlend.Additive : SpriteBlend.Alpha;

            // Above the grids, which top out at fourteen, and in front of them, so the row
            // reads as a banner rather than tangling with the cubes.
            m_scene.SetLocalPosition(entity, new Float3(x0 + (Spacing * i), 16.0f, -8.0f));
        }
    }

    /// The same logo projected onto the floor: a box straddling it, rotated so its local plus Z
    /// points straight down, which is the direction a decal sprays along.
    private void SpawnDecalDemo()
    {
        if ((m_logo == null) || !m_logo.View.IsValid)
        {
            return;
        }

        DecalComponentManager? decals = m_scene!.GetSystem<DecalComponentManager>();
        if (decals == null)
        {
            return;
        }

        EntityHandle entity = m_scene.CreateEntity("floorDecal");
        ref DecalComponent decal = ref decals.Add(entity);
        decal.Texture = m_logo.View;

        // An eight by eight footprint in a six deep box.
        decal.Size = new Float3(8.0f, 8.0f, 6.0f);
        decal.FadeStart = 0.0f;

        // About eighty degrees, so a near vertical face takes nothing.
        decal.FadeEnd = 1.4f;

        // On a clear patch: the props start at z of six.
        Transform transform = new Transform
        {
            Position = new Float3(0.0f, 0.0f, -3.0f),
            Rotation = Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), 1.5707963f),
        };
        m_scene.SetLocalTransform(entity, transform);
    }

    // ---- per frame ----

    private void AnimateScene(float deltaTime)
    {
        m_angle += deltaTime;

        Quaternion spin = Quaternion.FromAxisAngle(new Float3(0.3f, 1.0f, 0.0f), m_angle);
        foreach (EntityHandle cube in m_cubes)
        {
            Transform transform = m_scene!.GetLocalTransform(cube);
            transform.Rotation = spin;
            m_scene.SetLocalTransform(cube, transform);
        }

        // The whole field sweeps sideways, so the coloured pools visibly slide as a group, and
        // each light bobs in depth on its own phase, so they cross froxel slices every frame.
        // A static binning would look identical without the second part.
        float sweep = 5.0f * MathF.Sin(m_angle * 0.6f);
        for (int k = 0; k < m_pointLights.Count; ++k)
        {
            Float3 position = m_lightBases[k];
            position.X += sweep;
            position.Z += 0.8f * MathF.Sin((m_angle * 1.3f) + (k * 0.5f));
            m_scene!.SetLocalPosition(m_pointLights[k], position);
        }
    }

    private void DrawDebug(IApplicationHost host, float deltaTime)
    {
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        if (m_showDebugDraw)
        {
            // Keyed to THIS scene, so a second scene's gizmos could never bleed in, and drawn
            // once per view through each view's own camera.
            DebugDraw draw = render.DebugScene(m_scene!);
            for (int k = 0; k < 4; ++k)
            {
                draw.DrawWireBoxCenter(new Float3(-7.5f + (5.0f * k), 1.25f, 10.0f),
                    new Float3(1.3f, 1.3f, 1.3f), new Color(1.0f, 1.0f, 0.0f, 1.0f));
                draw.DrawWireSphere(new Float3(-7.5f + (5.0f * k), 1.25f, 16.0f), 1.4f,
                    new Color(0.2f, 0.9f, 1.0f, 1.0f));
            }

            draw.DrawAxis(Float4x4.Identity(), 3.0f, true);
            draw.DrawGrid(new Float3(0.0f, 0.01f, 0.0f), 60.0f, 30,
                new Color(0.25f, 0.25f, 0.30f, 1.0f));
            draw.DrawArrow(new Float3(0.0f, 14.0f, 13.0f), new Float3(0.0f, 0.5f, 13.0f),
                new Color(1.0f, 0.5f, 0.0f, 1.0f));
            draw.DrawText3D(new Float3(0.0f, 0.5f, 0.0f), "origin",
                new Color(1.0f, 1.0f, 1.0f, 1.0f));

            render.DebugScreen.DrawScreenText(12.0f, 12.0f, "Debug Draw",
                new Color(0.6f, 1.0f, 0.6f, 1.0f), 2.0f);
        }

        float instant = (deltaTime > 0.0f) ? (1.0f / deltaTime) : 0.0f;
        m_fpsSmoothed = (m_fpsSmoothed > 0.0f)
            ? ((m_fpsSmoothed * 0.9f) + (instant * 0.1f))
            : instant;
        float milliseconds = (m_fpsSmoothed > 0.0f) ? (1000.0f / m_fpsSmoothed) : 0.0f;
        render.DebugScreen.DrawScreenText(12.0f, 34.0f,
            string.Create(CultureInfo.InvariantCulture,
                $"{m_fpsSmoothed:0} FPS  {milliseconds:0.0} ms"),
            new Color(1.0f, 1.0f, 0.4f, 1.0f), 2.0f);
    }

    /// A surface per split half, re fitted to the live window. Each half's content space equals
    /// its own pixel rect, so a viewport mouse reads local to that view.
    private void UpdateInputRouting(IInputManager input, IWindow window)
    {
        float width = window.Width;
        float height = window.Height;
        float halfWidth = width * 0.5f;

        if (m_router == null)
        {
            ContentFit left = new ContentFit(new Rectangle(0.0f, 0.0f, halfWidth, height),
                new Float2(halfWidth, height), FitMode.Stretch);
            ContentFit right = new ContentFit(
                new Rectangle(halfWidth, 0.0f, width - halfWidth, height),
                new Float2(width - halfWidth, height), FitMode.Stretch);

            m_surfaceLeft = new InputSurface(input, window.Id, left);
            m_surfaceRight = new InputSurface(input, window.Id, right);
            m_router = new InputRouter(input);
            m_router.AddSurface(m_surfaceLeft);
            m_router.AddSurface(m_surfaceRight);
        }

        m_surfaceLeft!.SetRegion(new Rectangle(0.0f, 0.0f, halfWidth, height));
        m_surfaceLeft.SetContentSize(new Float2(halfWidth, height));
        m_surfaceRight!.SetRegion(new Rectangle(halfWidth, 0.0f, width - halfWidth, height));
        m_surfaceRight.SetContentSize(new Float2(width - halfWidth, height));

        // What the panel is using this frame must not ALSO drive a camera, or scrolling a
        // slider flies the view.
        if (ImguiUi.HasContext())
        {
            ImguiUi.ReadCapture(out bool mouse, out bool keyboard);
            m_router.SetExternalCapture(mouse, keyboard);
        }

        m_router.Update();
    }

    // ---- the live controls ----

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

    /// A fresh material rather than a mutated one: the renderer keys instances by identity and
    /// prunes what nothing references, so replacing it is the clean live tweak.
    private void ApplyFloorMaterial()
    {
        MeshComponentManager? meshes = m_scene!.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        ref MeshComponent mesh = ref meshes.Edit(m_floorEntity);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref mesh))
        {
            mesh.SetMaterial(Track(MaterialPresets.CreatePbr("lit",
                new Float4(0.12f, 0.45f, 0.22f, 1.0f), m_floorMetallic, m_floorRoughness)));
        }
    }

    /// The light shines along its entity's forward, so yaw about up then pitch down.
    private void ApplyKeyLightDirection()
    {
        if ((m_scene == null) || !m_keyLight.IsAssigned)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_keyLight);
        transform.Rotation = Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_keyYaw)
            * Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), m_keyPitch);
        m_scene.SetLocalTransform(m_keyLight, transform);
    }

    private void CycleSkyMode()
    {
        EnvironmentSystem? environments = m_scene!.GetSystem<EnvironmentSystem>();
        if (environments == null)
        {
            return;
        }

        EnvironmentSettings settings = environments.Environment;
        settings.SkyMode = settings.SkyMode switch
        {
            SkyMode.Procedural => SkyMode.Analytic,
            SkyMode.Analytic => SkyMode.HDREquirect,
            SkyMode.HDREquirect => SkyMode.Cubemap,
            _ => SkyMode.Procedural,
        };
    }

    private void ToggleProbeParallax()
    {
        ReflectionProbeComponentManager? probes =
            m_scene!.GetSystem<ReflectionProbeComponentManager>();
        if (probes == null)
        {
            return;
        }

        ref ReflectionProbeComponent probe = ref probes.Edit(m_probeEntity);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref probe))
        {
            probe.Parallax = !probe.Parallax;
        }
    }

    /// The player is created lazily by the manager, so the trigger has to go through the
    /// component rather than a player the sample holds.
    private void FireGraphNext()
    {
        if ((m_scene == null) || !m_graphCharacter.IsAssigned)
        {
            return;
        }

        AnimationGraphComponentManager? graphs =
            m_scene.GetSystem<AnimationGraphComponentManager>();
        if (graphs == null)
        {
            return;
        }

        ref readonly AnimationGraphComponent component = ref graphs.Get(m_graphCharacter);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(in component))
        {
            component.Player?.SetTrigger("Next");
        }
    }

    // ---- the debug panel ----

    /// Wired straight to the live settings: editing one of these re-runs the IBL precompute
    /// next frame, so the ambient updates while the slider is moving.
    private void BuildDebugUI(RenderSubsystem? render)
    {
        if (m_scene == null)
        {
            return;
        }

        _ = ImguiUi.Begin("Environment");

        if (render != null)
        {
            BuildPostRows(render);
            BuildFloorRows();
            BuildAntiAliasRows(render);
        }

        BuildSkyRows();
        BuildLightRows();
        BuildProbeRows();

        if (m_graphCharacter.IsAssigned)
        {
            ImguiUi.SeparatorText("Animation");
            if (ImguiUi.Button("Fire the graph's 'Next' (G)"))
            {
                FireGraphNext();
            }
        }

        ImguiUi.SeparatorText("Debug");
        if (render != null)
        {
            bool culling = render.ViewCulling;
            if (ImguiUi.Checkbox("View frustum cull", ref culling))
            {
                render.ViewCulling = culling;
            }

            if (culling)
            {
                render.ViewCullStats(out uint culled, out uint total);
                ImguiUi.SameLine();
                ImguiUi.TextDisabled($"({culled}/{total})");
            }
        }

        _ = ImguiUi.Checkbox("Debug draw (gizmos, grid, axes)", ref m_showDebugDraw);
        ImguiUi.End();
    }

    private static void BuildPostRows(RenderSubsystem render)
    {
        float exposure = render.Exposure;
        if (ImguiUi.SliderFloat("Exposure", ref exposure, 0.05f, 8.0f))
        {
            render.Exposure = exposure;
        }

        bool sharing = render.InstanceSharing;
        if (ImguiUi.Checkbox("Instance sharing", ref sharing))
        {
            render.InstanceSharing = sharing;
        }

        int aoMode = (int)render.AoMode;
        if (ImguiUi.Combo("AO mode", ref aoMode, ["Off", "GTAO", "SSAO"]))
        {
            render.AoMode = (AoMode)aoMode;
        }

        if (render.AoMode != AoMode.Off)
        {
            float strength = render.AoStrength;
            if (ImguiUi.SliderFloat("AO strength", ref strength, 0.0f, 1.0f))
            {
                render.AoStrength = strength;
            }

            float radius = render.AoRadius;
            if (ImguiUi.SliderFloat("AO radius", ref radius, 0.1f, 3.0f))
            {
                render.AoRadius = radius;
            }

            float intensity = render.AoIntensity;
            if (ImguiUi.SliderFloat("AO power", ref intensity, 0.5f, 4.0f))
            {
                render.AoIntensity = intensity;
            }
        }

        // The debug views force a generator on and show its buffer straight to screen: a good
        // view space normal ramps smoothly with orientation, view Z ramps with distance, and
        // occlusion darkens only in creases.
        int aoDebug = render.AoDebug;
        if (ImguiUi.Combo("AO debug", ref aoDebug,
            ["Off", "AO", "Normal.x", "Normal.y", "Normal.z", "View Z", "Raw depth"]))
        {
            render.AoDebug = aoDebug;
        }

        ImguiUi.Separator();

        bool ssr = render.SsrEnabled;
        if (ImguiUi.Checkbox("SSR (screen space reflections)", ref ssr))
        {
            render.SsrEnabled = ssr;
        }

        if (!render.SsrEnabled)
        {
            return;
        }

        SsrParams parameters = render.SsrParams;
        _ = ImguiUi.Checkbox("SSR temporal", ref parameters.Temporal);
        _ = ImguiUi.SliderFloat("SSR intensity", ref parameters.Intensity, 0.0f, 1.0f);
        _ = ImguiUi.SliderFloat("SSR glossy (0 is sharp)", ref parameters.Glossy, 0.0f, 2.0f);
        _ = ImguiUi.SliderFloat("SSR thickness", ref parameters.Thickness, 0.05f, 3.0f);
        _ = ImguiUi.SliderFloat("SSR rough cutoff", ref parameters.RoughnessCutoff, 0.0f, 1.0f);
        _ = ImguiUi.SliderInt("SSR steps", ref parameters.MaxSteps, 16, 256);

        if (parameters.Temporal)
        {
            _ = ImguiUi.SliderFloat("SSR history", ref parameters.HistoryBlend, 0.0f, 0.98f);
            _ = ImguiUi.SliderFloat("SSR ghost reject", ref parameters.GhostReject, 0.0f,
                20.0f);
        }

        _ = ImguiUi.Combo("SSR debug", ref parameters.Debug,
            ["Off", "Raw reflection", "Hit UV", "Weight", "Reflect dir"]);
    }

    /// The reflection eye test wants a TUNABLE reflector: roughness feeds the cutoff and the
    /// cone gather, metallic drives how much there is to reflect.
    private void BuildFloorRows()
    {
        bool changed = ImguiUi.SliderFloat("Floor metallic", ref m_floorMetallic, 0.0f, 1.0f);
        changed |= ImguiUi.SliderFloat("Floor roughness", ref m_floorRoughness, 0.0f, 1.0f);
        if (changed)
        {
            ApplyFloorMaterial();
        }
    }

    private static void BuildAntiAliasRows(RenderSubsystem render)
    {
        ImguiUi.Separator();

        bool taa = render.TaaEnabled;
        if (ImguiUi.Checkbox("TAA", ref taa))
        {
            render.TaaEnabled = taa;
        }

        if (render.TaaEnabled)
        {
            float blend = render.TaaBlend;
            if (ImguiUi.SliderFloat("TAA history", ref blend, 0.80f, 0.995f, "%.3f"))
            {
                render.TaaBlend = blend;
            }

            float gamma = render.TaaGamma;
            if (ImguiUi.SliderFloat("TAA variance", ref gamma, 0.5f, 2.5f))
            {
                render.TaaGamma = gamma;
            }

            float motion = render.TaaMotionScale;
            if (ImguiUi.SliderFloat("TAA motion (per px)", ref motion, 0.0f, 0.25f, "%.3f"))
            {
                render.TaaMotionScale = motion;
            }
        }
        else
        {
            // The fallback, never stacked with TAA: two temporal passes would fight.
            bool fxaa = render.FxaaEnabled;
            if (ImguiUi.Checkbox("FXAA", ref fxaa))
            {
                render.FxaaEnabled = fxaa;
            }

            if (render.FxaaEnabled)
            {
                float subpixel = render.FxaaSubpixel;
                if (ImguiUi.SliderFloat("FXAA subpixel", ref subpixel, 0.0f, 1.0f))
                {
                    render.FxaaSubpixel = subpixel;
                }
            }
        }

        bool bloom = render.BloomEnabled;
        if (ImguiUi.Checkbox("Bloom", ref bloom))
        {
            render.BloomEnabled = bloom;
        }

        if (render.BloomEnabled)
        {
            float intensity = render.BloomIntensity;
            if (ImguiUi.SliderFloat("Bloom intensity", ref intensity, 0.0f, 0.5f, "%.3f"))
            {
                render.BloomIntensity = intensity;
            }

            float threshold = render.BloomThreshold;
            if (ImguiUi.SliderFloat("Bloom threshold", ref threshold, 0.0f, 4.0f))
            {
                render.BloomThreshold = threshold;
            }
        }
    }

    private void BuildSkyRows()
    {
        EnvironmentSystem? environments = m_scene!.GetSystem<EnvironmentSystem>();
        if (environments == null)
        {
            return;
        }

        EnvironmentSettings settings = environments.Environment;

        int mode = (int)settings.SkyMode;
        if (ImguiUi.Combo("Sky mode", ref mode,
            ["Procedural", "Analytic (Preetham)", "HDR equirect", "Cubemap"]))
        {
            settings.SkyMode = (SkyMode)mode;
        }

        _ = ImguiUi.SliderFloat("Sky intensity", ref settings.SkyIntensity, 0.0f, 4.0f);

        bool procedural = settings.SkyMode == SkyMode.Procedural;
        bool analytic = settings.SkyMode == SkyMode.Analytic;

        // Only the untextured modes have an analytic sun disc to size, so the rest of the rows
        // would be inert.
        if (procedural || analytic)
        {
            _ = ImguiUi.SliderFloat("Sun intensity", ref settings.SunIntensity, 0.0f, 8.0f);
            _ = ImguiUi.SliderFloat("Sun size (deg)", ref settings.SunAngularSize, 0.1f, 10.0f);
        }

        if (analytic)
        {
            _ = ImguiUi.SliderFloat("Turbidity", ref settings.Turbidity, 1.7f, 10.0f);
        }

        if (!procedural)
        {
            return;
        }

        _ = ImguiUi.ColorEdit("Horizon", ref settings.SkyHorizon);
        _ = ImguiUi.ColorEdit("Zenith", ref settings.SkyZenith);
        _ = ImguiUi.ColorEdit("Ground", ref settings.SkyGround);
    }

    /// The light that actually shades surfaces, as opposed to the sky's sun disc above: two
    /// different things that both say "sun".
    private void BuildLightRows()
    {
        LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
        if ((lights == null) || !m_keyLight.IsAssigned)
        {
            return;
        }

        ref LightComponent light = ref lights.Edit(m_keyLight);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref light))
        {
            return;
        }

        ImguiUi.SeparatorText("Directional light");
        _ = ImguiUi.SliderFloat("Light intensity", ref light.Intensity, 0.0f, 8.0f);
        _ = ImguiUi.ColorEdit("Light colour", ref light.Color);

        bool changed = ImguiUi.SliderAngle("Pitch", ref m_keyPitch, -89.0f, 0.0f);
        changed |= ImguiUi.SliderAngle("Yaw", ref m_keyYaw, -180.0f, 180.0f);
        if (changed)
        {
            ApplyKeyLightDirection();
        }
    }

    private void BuildProbeRows()
    {
        ReflectionProbeComponentManager? probes =
            m_scene!.GetSystem<ReflectionProbeComponentManager>();
        if ((probes == null) || !m_probeEntity.IsAssigned)
        {
            return;
        }

        ref ReflectionProbeComponent probe = ref probes.Edit(m_probeEntity);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref probe))
        {
            return;
        }

        ImguiUi.SeparatorText("Reflection probe");
        _ = ImguiUi.Checkbox("Box parallax", ref probe.Parallax);
        _ = ImguiUi.SliderFloat("Probe intensity", ref probe.Intensity, 0.0f, 4.0f);
    }
}
