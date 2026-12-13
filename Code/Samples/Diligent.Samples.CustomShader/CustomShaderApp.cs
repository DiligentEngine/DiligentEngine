using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Graphics;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shaders;
using Diligent.Shell;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.CustomShader;

/// A LOW-LEVEL custom shader end to end: a toon (cel) shader, one file with VSMain and PSMain
/// (Data/Samples/Shaders/toon/toon.hlsl), registered with the render subsystem's shader system
/// under the name "toon", and materials built in code whose properties lay out the shader's set-2
/// block. Nothing in the renderer knows about it: a material's property list derives its bind
/// group layout and pipeline, and the shader keeps the frame's contract (sets 0, 1 and 3, the
/// vertex input and the five G-buffer targets).
///
/// What it exercises: distinct draws and an instanced batch of one material (the INSTANCED vertex
/// variant), a masked material (the ALPHA_TEST variant), a sun's cascaded shadows and a point
/// light's cube shadow received by toon surfaces, toon casters in those shadows (the built-in
/// depth shaders), TAA (the motion vectors the toon pixel shader writes) and, beside it, the
/// engine's PBR for comparison, and the glTF Fox, skinned and walking, in toon (the SKINNED
/// variant). WASD and the right button fly; Esc quits.
public sealed class CustomShaderApp : DefaultApplication
{
    private const string ShaderFile = "Samples/Shaders/toon/toon.hlsl";
    private const string OutputDir = "Output/CustomShader";
    private const string ModelFile = "Samples/Models/Fox/glTF/Fox.gltf";

    private readonly CookedModel m_model = new CookedModel();

    /// What the scene's mesh components point at, kept alive as long as they are.
    private readonly List<StaticMesh> m_meshes = [];
    private readonly List<Material> m_materials = [];

    private Scene? m_scene;
    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_ring = EntityHandle.Invalid;
    private EntityHandle m_torus = EntityHandle.Invalid;
    private float m_time;
    private FlyCamera m_fly = new FlyCamera();

    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnStartup(host);

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if ((render == null) || (render.Shaders == null) || !RegisterToonShader(render.Shaders))
        {
            return;
        }

        m_scene = PrimaryScenes.CreateScene("custom-shader");
        EnvironmentSystem? environment = m_scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            environment.Environment.AmbientColor = new Color(0.45f, 0.5f, 0.6f, 1.0f);
            environment.Environment.AmbientIntensity = 0.6f;
        }

        {
            // TAA, so the toon shader's motion vectors are in use: the antialiasing is the
            // quality level's, so the sample draws at a level that runs TAA.
            RenderQualitySettings quality = new RenderQualitySettings();
            render.Quality.CopyTo(quality);
            quality.Antialiasing = AaMode.TAA;
            render.SetQuality(quality);
        }

        m_camera = m_scene.CreateEntity("camera");
        m_scene.GetSystem<CameraComponentManager>()?.Add(m_camera);
        m_fly.Position = new Float3(0.0f, 4.0f, 13.0f);
        m_fly.Pitch = -0.25f;
        m_fly.MoveSpeed = 6.0f;
        m_fly.FastSpeed = 18.0f;

        BuildScene();
        BuildLights();
        SpawnToonFox(host);

        Console.WriteLine("CustomShader: a toon shader from Data/Samples/Shaders/toon.");
        Console.WriteLine("WASD and the right button fly, Esc quits.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        IInputManager? input = host.Shell?.Input;
        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
            if ((input.Keyboard != null) && input.Keyboard.IsKeyPressed(KeyCode.Escape))
            {
                host.RequestExit(0);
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

        // Motion for TAA to reproject: the ring of cubes turns, the torus spins.
        m_time += deltaTime;
        Transform ring = m_scene.GetLocalTransform(m_ring);
        ring.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), m_time * 0.4f);
        m_scene.SetLocalTransform(m_ring, ring);
        Transform spin = m_scene.GetLocalTransform(m_torus);
        spin.Rotation = Quaternion.FromAxisAngle(new Float3(1, 0, 0), m_time * 1.3f);
        m_scene.SetLocalTransform(m_torus, spin);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if ((m_scene != null) && (frame.Height > 0))
        {
            CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
            if (cameras != null)
            {
                ref CameraComponent camera = ref cameras.Edit(m_camera);
                camera.Aspect = (float)frame.Width / frame.Height;
            }
        }

        RenderFrame(host, ref frame);

        // The --screenshot copy.
        FinishFrame(host, ref frame);
    }

    public override void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        host.Graphics?.Raw?.WaitIdle();
        base.OnShutdown(host);
        m_model.Dispose();
    }

    /// The shader, one file with both stages (VSMain and PSMain), read from the data root. Its
    /// properties block becomes the generated set-2 declarations (as a shader asset's cook does
    /// it), and each stage is registered by name with its entry point and the variants it
    /// declares. A registered source wins over the cooked pack and compiles on first use (DXC, so
    /// a development build: a compiler free dist cannot compile it). Every module made from it
    /// records its entry, so the renderer's pipelines run VSMain and PSMain unbidden.
    private bool RegisterToonShader(ShaderSystem shaders)
    {
        string path = DataPath(ShaderFile);
        List<byte> bytes = [];
        if (ReadFile(path, bytes).IsError)
        {
            Console.Error.WriteLine($"CustomShader: missing the toon shader: {path}");
            return false;
        }

        string text = Encoding.UTF8.GetString(bytes.ToArray());
        StringBuilder expanded = new StringBuilder();
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Expand(text, "toon.hlsl", expanded, block);
        foreach (ShaderPropertyError error in block.Errors)
        {
            Console.Error.WriteLine($"CustomShader: toon.hlsl:{error.Line}: {error.Message}");
        }

        if (!block.IsOk)
        {
            return false;
        }

        string source = expanded.ToString();
        shaders.RegisterSource("toon", Diligent.Shaders.ShaderStage.Vertex, source, "VSMain",
            ShaderVariants.ParseStageVariantDirective(text, Diligent.Shaders.ShaderStage.Vertex).Mask);
        shaders.RegisterSource("toon", Diligent.Shaders.ShaderStage.Fragment, source, "PSMain",
            ShaderVariants.ParseStageVariantDirective(text, Diligent.Shaders.ShaderStage.Fragment).Mask);
        return true;
    }

    /// The toon material: the properties toon.hlsl's block declares, in its order, so the builder
    /// lays them out where the generated set-2 block puts them (both pack by HLSL's rules), then
    /// the albedo map and its sampler, t0 and s0.
    private Material CreateToon(string name, Float4 baseColor, Float4 shadowColor,
        float bands = 3.0f)
    {
        Material material = new MaterialBuilder(name)
            .Shader("toon")
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", baseColor)
            .Color("ShadowColor", shadowColor)
            .Color("RimColor", new Float4(1.0f, 0.95f, 0.85f, 1.0f))
            .Float("Bands", bands)
            .Float("RimPower", 3.0f)
            .Float("RimIntensity", 0.6f)
            .Float("AlphaCutoff", 0.5f)
            .Texture("AlbedoMap")
            .Sampler("MainSampler")
            .Build();
        m_materials.Add(material);
        return material;
    }

    private StaticMesh Own(StaticMesh mesh)
    {
        m_meshes.Add(mesh);
        return mesh;
    }

    private EntityHandle AddMesh(string name, StaticMesh mesh, Material? material,
        Float3 position, EntityHandle parent = default)
    {
        EntityHandle entity = m_scene!.CreateEntity(name);
        if (parent.IsAssigned)
        {
            m_scene.SetParent(entity, parent);
        }

        m_scene.SetLocalPosition(entity, position);
        ref MeshComponent component = ref m_scene.GetSystem<MeshComponentManager>()!.Add(entity);
        component.Mesh.SetDirect(mesh);
        component.SetMaterial(material!);
        return entity;
    }

    private void BuildScene()
    {
        StaticMesh sphere = Own(Primitives.Sphere(0.8f, 48, 24));
        StaticMesh cube = Own(Primitives.Cube(0.7f));
        StaticMesh plane = Own(Primitives.Plane(30.0f, 30.0f));

        // The floor: toon, so it RECEIVES the shadows the toon shader samples itself.
        _ = AddMesh("floor", plane, CreateToon("ToonFloor",
            new Float4(0.75f, 0.75f, 0.72f, 1.0f), new Float4(0.35f, 0.38f, 0.5f, 1.0f), 2.0f),
            new Float3(0.0f, 0.0f, 0.0f));

        // Five toon styles in a row: distinct materials, distinct draws.
        (Float4 Color, Float4 Shade, float Bands)[] styles =
        [
            (new Float4(0.9f, 0.2f, 0.2f, 1.0f), new Float4(0.35f, 0.08f, 0.15f, 1.0f), 2.0f),
            (new Float4(0.2f, 0.45f, 0.95f, 1.0f), new Float4(0.1f, 0.1f, 0.35f, 1.0f), 3.0f),
            (new Float4(0.3f, 0.85f, 0.35f, 1.0f), new Float4(0.1f, 0.3f, 0.2f, 1.0f), 4.0f),
            (new Float4(1.0f, 0.8f, 0.25f, 1.0f), new Float4(0.45f, 0.25f, 0.1f, 1.0f), 3.0f),
            (new Float4(0.7f, 0.35f, 0.9f, 1.0f), new Float4(0.25f, 0.1f, 0.35f, 1.0f), 5.0f),
        ];

        for (int i = 0; i < 5; i++)
        {
            _ = AddMesh("style", sphere, CreateToon("ToonStyle", styles[i].Color,
                styles[i].Shade, styles[i].Bands),
                new Float3(-5.0f + (2.5f * i), 0.8f, 0.0f));
        }

        // A ring of twelve cubes sharing ONE material and mesh: drawn as an instanced batch, the
        // INSTANCED vertex variant of the toon shader.
        m_ring = m_scene!.CreateEntity("ring");
        m_scene.SetLocalPosition(m_ring, new Float3(0.0f, 0.5f, -5.0f));
        Material ringToon = CreateToon("ToonRing", new Float4(0.95f, 0.6f, 0.2f, 1.0f),
            new Float4(0.4f, 0.15f, 0.1f, 1.0f), 3.0f);
        for (int i = 0; i < 12; i++)
        {
            float angle = MathF.PI * 2.0f * i / 12.0f;
            _ = AddMesh("ringCube", cube, ringToon,
                new Float3(3.0f * MathF.Cos(angle), 0.0f, 3.0f * MathF.Sin(angle)), m_ring);
        }

        // A spinning torus (motion vectors under TAA) and, beside it, the engine's PBR on the
        // same kind of surface, for comparison.
        StaticMesh torus = Own(Primitives.Torus(0.8f, 0.3f));
        m_torus = AddMesh("torus", torus, CreateToon("ToonTorus",
            new Float4(0.25f, 0.85f, 0.85f, 1.0f), new Float4(0.05f, 0.2f, 0.3f, 1.0f), 3.0f),
            new Float3(-3.0f, 1.3f, 3.5f));
        Material pbr = MaterialPresets.CreatePbr("Pbr", new Float4(0.25f, 0.85f, 0.85f, 1.0f),
            0.0f, 0.4f);
        m_materials.Add(pbr);
        _ = AddMesh("pbr", sphere, pbr, new Float3(3.0f, 0.8f, 3.5f));

        // A masked toon material: drawn through the shader's ALPHA_TEST variant (with no texture
        // its alpha is 1 throughout, so nothing is cut: the variant compiles and draws).
        Material masked = CreateToon("ToonMasked", new Float4(0.9f, 0.9f, 0.95f, 1.0f),
            new Float4(0.3f, 0.3f, 0.45f, 1.0f), 3.0f);
        masked.Pipeline.BlendMode = BlendMode.Masked;
        _ = AddMesh("masked", cube, masked, new Float3(0.0f, 2.6f, 2.0f));
    }

    private void BuildLights()
    {
        LightComponentManager? lights = m_scene!.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        EntityHandle sun = m_scene.CreateEntity("sun");
        Transform transform = m_scene.GetLocalTransform(sun);
        transform.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), -0.7f)
            * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.8f);
        m_scene.SetLocalTransform(sun, transform);
        ref LightComponent sunLight = ref lights.Add(sun);
        sunLight.Type = LightType.Directional;
        sunLight.Intensity = 2.5f;
        sunLight.CastsShadows = true;

        EntityHandle lamp = m_scene.CreateEntity("lamp");
        m_scene.SetLocalPosition(lamp, new Float3(2.0f, 2.5f, -3.0f));
        ref LightComponent lampLight = ref lights.Add(lamp);
        lampLight.Type = LightType.Point;
        lampLight.Color = new Color(1.0f, 0.5f, 0.2f, 1.0f);
        lampLight.Intensity = 30.0f;
        lampLight.Range = 9.0f;
        lampLight.CastsShadows = true;
    }

    /// The Fox (glTF, skinned and animated), cooked at startup into this sample's own output
    /// database, then drawn with toon materials that keep its texture: the SKINNED variant.
    private void SpawnToonFox(IApplicationHost host)
    {
        IDevice? device = host.Graphics?.Raw;
        if (!m_model.Open(DataPath(OutputDir), device))
        {
            return;
        }

        string path = DataPath(ModelFile);
        if (!FileExists(path))
        {
            Console.WriteLine($"CustomShader: no model at {ModelFile}, no Fox.");
            return;
        }

        if (!m_model.Cook("Fox", path, 2.0f))
        {
            return;
        }

        ModelResource resource = m_model.Resource!;
        if ((resource.Skeleton.Get == null) || (m_model.Clips.Count == 0))
        {
            return;
        }

        // One toon material per Fox material, keeping its albedo texture.
        List<Material> toonMaterials = [];
        foreach (Proxy<Material> source in resource.Materials)
        {
            Material toon = CreateToon("ToonFox", new Float4(1.0f, 1.0f, 1.0f, 1.0f),
                new Float4(0.45f, 0.2f, 0.12f, 1.0f), 3.0f);
            Material? sourceMaterial = source.Get;
            if (sourceMaterial != null)
            {
                int albedo = sourceMaterial.GetPropertyIndex("AlbedoMap");
                if (albedo >= 0)
                {
                    toon.SetDefaultTexture("AlbedoMap",
                        sourceMaterial.GetDefaultTexture(albedo));
                }
            }

            toonMaterials.Add(toon);
        }

        EntityHandle root = m_scene!.CreateEntity("fox");
        Transform rootTransform = new Transform
        {
            Position = new Float3(5.5f, 0.0f, 3.0f),
            Scale = new Float3(m_model.Fit, m_model.Fit, m_model.Fit),
        };

        m_scene.SetLocalTransform(root, rootTransform);

        MeshComponentManager meshes = m_scene.GetSystem<MeshComponentManager>()!;
        List<EntityHandle> entities = [];
        List<EntityHandle> skinned = [];
        List<int> slots = [];
        List<Material?> meshMaterials = [];
        foreach (ModelNode node in resource.Nodes)
        {
            EntityHandle entity = m_scene.CreateEntity(node.Name);
            m_scene.SetLocalTransform(entity, node.LocalTransform);
            entities.Add(entity);
        }

        for (int i = 0; i < resource.Nodes.Count; i++)
        {
            ModelNode node = resource.Nodes[i];
            if ((node.ParentIndex >= 0) && (node.ParentIndex < entities.Count))
            {
                m_scene.SetParent(entities[i], entities[node.ParentIndex]);
            }
            else
            {
                m_scene.SetParent(entities[i], root);
            }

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
            resource.MeshMaterialIndices(node.MeshIndex, slots);
            meshMaterials.Clear();
            foreach (int slot in slots)
            {
                meshMaterials.Add(((slot >= 0) && (slot < toonMaterials.Count))
                    ? toonMaterials[slot]
                    : null);
            }

            component.SetMaterials(meshMaterials.ToArray());
            if (resource.MeshSkinned[node.MeshIndex])
            {
                skinned.Add(entities[i]);
            }
        }

        SkeletalAnimationComponentManager? animations =
            m_scene.GetSystem<SkeletalAnimationComponentManager>();
        if ((animations == null) || (skinned.Count == 0))
        {
            return;
        }

        ref SkeletalAnimationComponent animation = ref animations.Add(root);
        animation.Skeleton.SetDirect(resource.Skeleton.Get);

        // The Fox's clips are Survey, Walk and Run: Walk if it is there.
        animation.Clip.SetDirect(m_model.Clips[System.Math.Min(1, m_model.Clips.Count - 1)]);

        // The list is null until something fills it, as the component declares it.
        animation.MeshEntities ??= [];
        foreach (EntityHandle entity in skinned)
        {
            animation.MeshEntities.Add(new EntityRef(m_scene!.GetEntityId(entity)));
        }
    }
}
