using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// What is entered is what is seen: every authored colour is sRGB, like an sRGB image, and the
/// renderer works in linear. Extraction is where the one decode happens.
public sealed class ColourExtractTests
{
    [Fact]
    public void AuthoredColoursReachRenderDataDecodedToLinear()
    {
        Color authored = new Color(0.5f, 0.25f, 0.75f, 0.5f);
        Color linear = ToLinear(authored);

        using Scene scene = new Scene("colours");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
        DecalComponentManager decals = scene.AddSystem<DecalComponentManager>();
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        EnvironmentSystem environment = scene.AddSystem<EnvironmentSystem>();
        StaticMesh cube = Primitives.Cube(1.0f);
        MaterialBuilder builder = new MaterialBuilder("lit");
        Material material = builder.Shader("forward").Build();

        // Extraction only stores the view, so a handle no device made is enough.
        TextureViewHandle view = new TextureViewHandle(0, (1 << 24) | 1);

        EntityHandle setOwner = scene.CreateEntity("set");
        ref InstancedMeshComponent set = ref sets.Add(setOwner);
        set.Mesh.SetDirect(cube);
        set.Color = authored;
        set.Tints!.Add(new Color(0.5f, 0.5f, 0.5f, 1.0f));

        // A mutation, so the tints are read again.
        set.SetInstances(System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(set.Instances)[..1]);

        ref SpriteComponent sprite = ref sprites.Add(scene.CreateEntity("sprite"));
        sprite.Texture = view;
        sprite.Tint = authored;
        ref DecalComponent decal = ref decals.Add(scene.CreateEntity("decal"));
        decal.Texture = view;
        decal.Color = authored;
        lights.Add(scene.CreateEntity("light")).Color = authored;
        cameras.Add(scene.CreateEntity("camera")).ClearColor = authored;
        environment.Environment.AmbientColor = authored;
        environment.Environment.AmbientIntensity = 1.0f;
        environment.Environment.SkyHorizon = authored;
        environment.Environment.SkyZenith = authored;
        environment.Environment.SkyGround = authored;
        scene.UpdateTransforms();

        // A scene of its own for the plain mesh: ExtractSceneInto gathers several kinds of item.
        using Scene meshScene = new Scene("mesh");
        MeshComponentManager meshes = meshScene.AddSystem<MeshComponentManager>();
        EntityHandle meshOwner = meshScene.CreateEntity("mesh");
        ref MeshComponent mesh = ref meshes.Add(meshOwner);
        mesh.Mesh.SetDirect(cube);
        mesh.SetMaterial(material);
        mesh.Color = authored;
        meshScene.UpdateTransforms();
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSceneInto(meshScene, snapshot);
            Assert.Equal(1, snapshot.Size);
            Assert.True(Same(((MeshRenderData)snapshot.Items[0]!).Color, linear));
        }

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(1, snapshot.Size);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.True(Same(data.Color, linear));
            Assert.False(data.Tints.IsEmpty);

            // Per instance tints too, and the authored list is untouched.
            Assert.True(IsNear(data.Tints.Span[0].R, SrgbToLinear(0.5f)));
            Assert.True(IsNear(sets.Get(setOwner).Tints![0].R, 0.5f));
        }

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
            Assert.Equal(1, snapshot.Size);
            Assert.True(Same(((SpriteRenderData)snapshot.Items[0]!).Tint, linear));
        }

        using ExtractedScene rest = new ExtractedScene();
        RenderExtract.ExtractDecalsInto(scene, rest);
        RenderExtract.ExtractLightsInto(scene, rest);
        RenderExtract.ExtractEnvironmentInto(scene, rest);
        Assert.Equal(1, rest.Decals.Length);
        Assert.True(Same(rest.Decals[0].Color, linear));
        Assert.Equal(1, rest.Lights.Length);
        Assert.True(Same3(rest.Lights[0].Color, linear));
        Assert.True(Same3(rest.Ambient, linear));
        Assert.True(Same3(rest.Sky.Horizon, linear));
        Assert.True(Same3(rest.Sky.Zenith, linear));
        Assert.True(Same3(rest.Sky.Ground, linear));

        ViewCamera viewCamera = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref viewCamera, out Color clear,
            out _));
        Assert.True(Same(clear, linear));
    }

    /// The defaults were picked while colours were read raw; written in sRGB, they decode to
    /// the same linear values, so a new scene looks as it did.
    [Fact]
    public void TheDefaultEnvironmentColoursAreSrgbAndRenderAsTheyAlwaysHave()
    {
        EnvironmentSettings environment = new EnvironmentSettings();
        Assert.True(DecodesTo(environment.AmbientColor, 0.10f, 0.12f, 0.16f));
        Assert.True(DecodesTo(environment.SkyHorizon, 0.52f, 0.60f, 0.70f));
        Assert.True(DecodesTo(environment.SkyZenith, 0.20f, 0.36f, 0.58f));
        Assert.True(DecodesTo(environment.SkyGround, 0.26f, 0.26f, 0.26f));
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    private static bool Same(Color a, Color b) => NearlyEqual(a, b, 1.0e-4f);

    private static bool Same3(Float3 a, Color b) =>
        IsNear(a.X, b.R) && IsNear(a.Y, b.G) && IsNear(a.Z, b.B);

    private static bool DecodesTo(Color c, float r, float g, float b)
    {
        Color l = ToLinear(c);
        return (Abs(l.R - r) < 2e-3f) && (Abs(l.G - g) < 2e-3f) && (Abs(l.B - b) < 2e-3f);
    }
}
