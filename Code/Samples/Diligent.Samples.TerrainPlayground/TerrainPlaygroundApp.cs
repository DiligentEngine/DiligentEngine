using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Heightfield;
using HeightfieldGrid = Diligent.Heightfield.Heightfield;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shaders;
using Imgui;
using Terrain;

namespace Diligent.Samples.TerrainPlayground;

/// The terrain showcase: a heightfield built IN CODE, wrapped in a resource with no cook behind
/// it, and drawn by the engine's chunked terrain renderer.
///
/// In code rather than cooked on purpose: a reference takes a direct product as readily as an
/// identity, so a sample can show the renderer without a content database anywhere near it.
public sealed class TerrainPlaygroundApp : DefaultApplication
{
    /// Four by four chunks, which is the smallest grid that shows the level of detail seams.
    private const int GridSize = 257;
    private const int SplatSize = 128;
    private const float WorldSize = 256.0f;
    private const float MaxHeight = 60.0f;
    private const float CasterRadius = 8.0f;

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_sun = EntityHandle.Invalid;
    private EntityHandle m_terrain = EntityHandle.Invalid;
    private EntityHandle m_caster = EntityHandle.Invalid;

    private HeightfieldGrid? m_heightfield;
    private TerrainResource? m_terrainResource;
    private SplatWeights? m_splat;

    /// What the grass layer's heads up display edits.
    private StaticMesh? m_grassMesh;
    private Material? m_grassMaterial;
    private float m_grassDensity = 1.5f;
    private float m_grassFadeStart = 60.0f;
    private float m_grassFadeEnd = 140.0f;
    private bool m_grassShadows;
    private StaticMesh? m_casterMesh;
    private Material? m_casterMaterial;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private FlyCamera m_fly = new FlyCamera();
    private float m_frameSmooth = 0.016f;

    // What the panel drives.
    private float m_sunAzimuth = 0.7f;
    private float m_sunElevation = 0.9f;
    private float m_lodBias;
    private TerrainType m_type = TerrainType.Hills;
    private float m_amplitude = 0.7f;
    private float m_frequency = 0.06f;
    private bool m_hole = true;
    private float m_holeRadius = 16.0f;
    private bool m_orbit = true;
    private float m_orbitTime;
    private readonly float m_orbitSpeed = 0.6f;
    private float m_casterHeight = 70.0f;
    private float m_orbitRadius = 75.0f;

    public override void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.Configure(host);

        // Dear ImGui and terrain are plugins: this process's host enables them. Dear ImGui adds
        // its own subsystem from what the app offers (its graphics device and data mount);
        // terrain adds the terrain and vegetation managers to scenes and their renderers.
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["imgui", "terrain"], new PluginLoadReport());
        }

        m_overlay = host.Subsystems.GetSubsystem<ImguiSubsystem>();
    }

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        m_scene = PrimaryScenes.CreateScene("terrain");

        EnvironmentSystem? environment = m_scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            environment.Environment.AmbientColor = new Color(0.45f, 0.52f, 0.62f, 1.0f);
            environment.Environment.AmbientIntensity = 0.5f;
        }

        // High and pulled back, angled down: the level of detail rings are only visible from
        // above them.
        m_camera = m_scene.CreateEntity("camera");
        CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            // Sky.
            cameras.Add(m_camera).ClearColor = new Color(0.55f, 0.70f, 0.90f, 1.0f);
        }

        m_fly.Position = new Float3(0.0f, 110.0f, 175.0f);
        m_fly.Pitch = -0.45f;

        m_sun = m_scene.CreateEntity("sun");
        LightComponentManager? lights = m_scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            ref LightComponent light = ref lights.Add(m_sun);
            light.Type = LightType.Directional;
            light.Color = new Color(1.0f, 0.96f, 0.88f, 1.0f);
            light.Intensity = 1.0f;

            // The terrain both casts and receives.
            light.CastsShadows = true;
        }

        ApplySun();

        m_heightfield = new HeightfieldGrid(GridSize, new Float2(WorldSize, WorldSize), 0.0f,
            MaxHeight);
        HeightfieldShapes.Generate(m_heightfield, m_type, m_amplitude, m_frequency);
        ApplyHole();

        m_terrainResource = new TerrainResource();

        // The product itself, not an id.
        m_terrainResource.Heightfield.SetDirect(m_heightfield);

        // A splat with palette layer nought painted on one half. There are no palette textures
        // here, so the terrain still shades from its height ramp: the paint is what drives the
        // GRASS.
        m_splat = new SplatWeights(SplatSize, SplatSize);
        PaintHalfSplat(m_splat);
        m_terrainResource.Weights.SetDirect(m_splat);

        m_terrain = m_scene.CreateEntity("terrain");
        TerrainComponentManager? terrains = m_scene.GetSystem<TerrainComponentManager>();
        if (terrains != null)
        {
            ref TerrainComponent component = ref terrains.Add(m_terrain);
            component.Terrain.SetDirect(m_terrainResource);
            component.LodBias = m_lodBias;
        }

        BuildGrass(host);

        // A sphere that orbits overhead, so the cascaded shadow is something that MOVES: a
        // static shadow is hard to tell from baked shading.
        m_caster = m_scene.CreateEntity("caster");
        MeshComponentManager? meshes = m_scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            m_casterMesh = Primitives.Sphere(CasterRadius);
            m_casterMaterial = MaterialPresets.CreatePbr("caster",
                new Float4(0.9f, 0.3f, 0.2f, 1.0f), 0.0f, 0.5f);

            ref MeshComponent mesh = ref meshes.Add(m_caster);
            mesh.Mesh.SetDirect(m_casterMesh);
            mesh.SetMaterial(m_casterMaterial);
        }

        ApplyCaster();
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);
        m_frameSmooth = (m_frameSmooth * 0.9f) + (deltaTime * 0.1f);

        if (m_overlay != null)
        {
            m_overlay.NewFrame(host.Shell?.Input, deltaTime);
            BuildPanel();
        }

        if (host.Shell != null)
        {
            m_fly.Update(host.Shell.Input.Keyboard, host.Shell.Input.Mouse, deltaTime);
        }

        if (m_scene == null)
        {
            return;
        }

        Transform cameraTransform = m_scene.GetLocalTransform(m_camera);
        cameraTransform.Position = m_fly.Position;
        cameraTransform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, cameraTransform);

        if (m_orbit)
        {
            m_orbitTime += deltaTime * m_orbitSpeed;
        }

        // Re-applied every frame so the sliders track live.
        ApplyCaster();
    }

    /// The grass: one layer slot on the terrain's vegetation component, following splat layer
    /// nought, so it grows on the painted half, not on the other, and thins to nothing at the
    /// fade.
    private void BuildGrass(IApplicationHost host)
    {
        TerrainVegetationComponentManager? vegetation =
            m_scene!.GetSystem<TerrainVegetationComponentManager>();
        if (vegetation == null)
        {
            return;
        }

        // A tuft.
        m_grassMesh = Primitives.Cone(0.24f, 1.4f);
        m_grassMaterial = MaterialPresets.CreatePbr("grass",
            new Float4(0.25f, 0.62f, 0.18f, 1.0f), 0.0f, 0.85f);

        // The tufts sway at their tips; the cone's base sits at a local y of -0.7. The wind is
        // the Wind effect's group, from the shader system's table (the effect block in
        // wind.hlsli).
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        ShaderEffect? wind = render?.Shaders?.EffectForFlag(ShaderFlags.Wind);
        if (wind != null)
        {
            m_grassMaterial.AddEffectGroup(wind);
        }

        m_grassMaterial.SetDefaultFloat("Wind.Strength", 0.18f);
        m_grassMaterial.SetDefaultFloat("Wind.Speed", 2.4f);
        m_grassMaterial.SetDefaultFloat("Wind.Height", 0.7f);

        ref TerrainVegetationComponent component = ref vegetation.Add(m_terrain);
        ProceduralVegetationLayer layer = new ProceduralVegetationLayer
        {
            Name = "Grass",
            Placement = VegetationPlacement.Splat,
            SplatLayer = 0,
            Density = m_grassDensity,
            ScaleRange = new Float2(0.7f, 1.4f),
            MaxSlopeDegrees = 40.0f,
            FadeStart = m_grassFadeStart,
            FadeEnd = m_grassFadeEnd,
            CastShadows = m_grassShadows,
        };
        layer.Mesh.SetDirect(m_grassMesh);

        Ref<Material> grass = new Ref<Material>(Guid.Empty);
        grass.SetDirect(m_grassMaterial);
        layer.Materials.Add(grass);
        component.ProceduralLayers!.Add(layer);
    }

    /// Palette layer nought one hot on one half; the base owns the rest.
    private static void PaintHalfSplat(SplatWeights splat)
    {
        Span<byte> indices = splat.Indices;
        Span<byte> weights = splat.Weights;
        for (int y = 0; y < splat.Height; ++y)
        {
            for (int x = 0; x < (splat.Width / 2); ++x)
            {
                int at = splat.TexelOffset(x, y);
                indices[at] = 0;
                weights[at] = 255;
            }
        }

        splat.BumpVersion();
    }

    /// The whole plane solid, then one cut disc when the hole is on. Kept apart from the shape
    /// generator so a regenerate leaves the cut where it is.
    private void ApplyHole()
    {
        if (m_heightfield == null)
        {
            return;
        }

        byte[] solid = new byte[m_heightfield.Holes.Length];
        _ = m_heightfield.SetHoles(solid);
        if (m_hole)
        {
            _ = HeightfieldHoles.Cut(m_heightfield, -30.0f, 70.0f, m_holeRadius);
        }

        m_heightfield.BumpVersion();
    }

    /// The light's forward is its travel direction: yaw about up, then pitch DOWN by the
    /// elevation, so a higher elevation is a higher sun.
    private void ApplySun()
    {
        if (m_scene == null)
        {
            return;
        }

        Quaternion rotation =
            Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_sunAzimuth)
            * Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -m_sunElevation);

        Transform transform = m_scene.GetLocalTransform(m_sun);
        transform.Rotation = rotation;
        m_scene.SetLocalTransform(m_sun, transform);
    }

    private void ApplyCaster()
    {
        if (m_scene == null)
        {
            return;
        }

        m_scene.SetLocalPosition(m_caster,
            new Float3(m_orbitRadius * MathF.Cos(m_orbitTime), m_casterHeight,
                m_orbitRadius * MathF.Sin(m_orbitTime)));
    }

    private void BuildPanel()
    {
        ImguiUi.SetNextWindowPos(12.0f, 12.0f);
        ImguiUi.SetNextWindowSize(320.0f, 0.0f);

        if (ImguiUi.Begin("TerrainPlayground"))
        {
            ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
                $"fps: {1.0f / MathF.Max(m_frameSmooth, 0.0001f):0}"));
            ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
                $"grid: {GridSize} x {GridSize}  ({WorldSize:0} x {WorldSize:0} m)"));
            ImguiUi.Separator();

            ImguiUi.TextDisabled("Sun");
            bool sunChanged = ImguiUi.SliderAngle("azimuth", ref m_sunAzimuth, 0.0f, 360.0f);
            sunChanged |= ImguiUi.SliderAngle("elevation", ref m_sunElevation, 5.0f, 90.0f);
            if (sunChanged)
            {
                ApplySun();
            }

            ImguiUi.Separator();
            ImguiUi.TextDisabled("Level of detail");
            if (ImguiUi.SliderFloat("LOD bias", ref m_lodBias, -2.0f, 4.0f))
            {
                TerrainComponentManager? terrains =
                    m_scene!.GetSystem<TerrainComponentManager>();
                if (terrains != null)
                {
                    ref TerrainComponent component = ref terrains.Edit(m_terrain);
                    if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component))
                    {
                        component.LodBias = m_lodBias;
                    }
                }
            }

            ImguiUi.TextDisabled("plus is coarser sooner, minus holds detail out");

            ImguiUi.Separator();
            ImguiUi.TextDisabled("Heightfield");

            int typeIndex = (int)m_type;
            bool regenerate = ImguiUi.Combo("type", ref typeIndex,
                ["Hills", "Dome", "Ripple", "Plateau"]);
            m_type = (TerrainType)typeIndex;

            regenerate |= ImguiUi.SliderFloat("amplitude", ref m_amplitude, 0.05f, 1.0f);
            regenerate |= ImguiUi.SliderFloat("frequency", ref m_frequency, 0.01f, 0.3f,
                "%.3f");
            if (ImguiUi.Button("Regenerate") || regenerate)
            {
                if (m_heightfield != null)
                {
                    HeightfieldShapes.Generate(m_heightfield, m_type, m_amplitude, m_frequency);
                }
            }

            // A cut disc off centre: nothing draws, casts, collides or grows there, and the sky
            // shows through from above.
            bool holeChanged = ImguiUi.Checkbox("hole (a cut disc at -30, 70)", ref m_hole);
            holeChanged |= ImguiUi.SliderFloat("hole radius", ref m_holeRadius, 2.0f, 40.0f,
                "%.0f");
            if (holeChanged)
            {
                ApplyHole();
            }

            ImguiUi.Separator();
            ImguiUi.TextDisabled("Shadow caster - watch its shadow sweep the terrain");
            _ = ImguiUi.Checkbox("orbit", ref m_orbit);
            _ = ImguiUi.SliderFloat("caster height", ref m_casterHeight, 12.0f, 130.0f, "%.0f");
            _ = ImguiUi.SliderFloat("orbit radius", ref m_orbitRadius, 0.0f, 115.0f, "%.0f");

            ImguiUi.Separator();
            ImguiUi.TextDisabled("Grass - splat layer 0, the painted half only");
            BuildGrassRows();

            ImguiUi.Separator();
            ImguiUi.TextDisabled(
                "WASD and QE to fly, hold the right button to look, Shift is fast.");
        }

        ImguiUi.End();
    }

    private void BuildGrassRows()
    {
        TerrainVegetationComponentManager? vegetation =
            m_scene!.GetSystem<TerrainVegetationComponentManager>();
        if (vegetation == null)
        {
            return;
        }

        ref TerrainVegetationComponent component = ref vegetation.Edit(m_terrain);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component)
            || (component.ProceduralLayers == null)
            || (component.ProceduralLayers.Count == 0))
        {
            return;
        }

        ProceduralVegetationLayer layer = component.ProceduralLayers[0];

        // Density is a SCATTER parameter, so editing it regrows the sets; the fade and the
        // shadow flag are draw state and take effect the same frame.
        bool changed = ImguiUi.SliderFloat("density /m2", ref m_grassDensity, 0.0f, 4.0f);
        changed |= ImguiUi.SliderFloat("fade start", ref m_grassFadeStart, 0.0f, 300.0f, "%.0f");
        changed |= ImguiUi.SliderFloat("fade end", ref m_grassFadeEnd, 0.0f, 400.0f, "%.0f");
        changed |= ImguiUi.Checkbox("grass casts shadows", ref m_grassShadows);
        if (changed)
        {
            layer.Density = m_grassDensity;
            layer.FadeStart = m_grassFadeStart;
            layer.FadeEnd = MathF.Max(m_grassFadeEnd, m_grassFadeStart);
            layer.CastShadows = m_grassShadows;
        }

        ImguiUi.Text(
            $"sets {vegetation.BuiltSetCount}, instances {vegetation.InstanceCount}");
    }
}
