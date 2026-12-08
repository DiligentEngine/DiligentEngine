using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// The per scene shadow composition, which is what a frame rendering SEVERAL SCENES side by
/// side depends on.
///
/// Every shadow input comes from the view's OWN scene: sourcing them from one primary scene
/// bleeds one scene's shadows into another and never renders the other's at all.
public sealed class RenderShadowCompositionTests
{
    /// Each scene's lights go up once a frame, into a ring sized for every scene. The upload
    /// ran per renderer run in every pass of every view, into a ring of 256 a frame: a scene
    /// with many lights, or two scenes, ran it out, and a view whose upload failed read the
    /// lights of whichever scene went first.
    [Fact]
    public void EachScenesLightsGoUpOnceAFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        const uint Lights = 200;
        using ExtractedScene first = new ExtractedScene();
        using ExtractedScene second = new ExtractedScene();
        ExtractedScene[] both = [first, second];
        foreach (ExtractedScene scene in both)
        {
            AddCube(scene, cube, material);
            for (uint i = 0; i < Lights; i++)
            {
                GpuLight light = new GpuLight
                {
                    Type = 1.0f,
                    PositionWS = new Float3(i, 2, 0),
                    Range = 3.0f,
                };

                scene.AddLight(light);
            }
        }

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        // Each scene drawn through two views: each scene's lights go up once, and the ring
        // holds both scenes' in the first frame.
        frame.Begin(fixture.Encoder, 0);
        foreach (ExtractedScene scene in both)
        {
            _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
        }

        frame.End();
        Assert.True(meshRenderer.LightSlotsPerFrame >= 2 * Lights);
        Assert.Equal(2 * Lights, meshRenderer.LightSlotsUsed);

        // One scene alone takes its lights once.
        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(first, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        _ = frame.AddView(first, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.Equal(Lights, meshRenderer.LightSlotsUsed);
    }

    /// Two scenes in ONE frame: only the one with a directional caster gets cascades, both
    /// bind the map, and both scenes' local casters get entries in the concatenated buffer at
    /// their own bases.
    [Fact]
    public void EachViewSourcesItsOwnScene()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        // One scene has a spot caster alone; the other has a directional caster too.
        using ExtractedScene sceneA = new ExtractedScene();
        AddCube(sceneA, cube, material);
        AddSpotCaster(sceneA, new Float3(0, 5, 0));

        using ExtractedScene sceneB = new ExtractedScene();
        AddCube(sceneB, cube, material);
        AddSpotCaster(sceneB, new Float3(7, 3, 2));
        DirectionalShadow directional = new DirectionalShadow
        {
            Direction = Normalized(new Float3(0.3f, -1.0f, 0.2f)),
            Valid = true,
        };

        sceneB.SetDirectionalShadow(directional);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(sceneA, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        _ = frame.AddView(sceneB, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(2, info.Length);

        // ONLY the scene with a caster of its own gets cascades.
        Assert.False(info[0].Directional);
        Assert.True(info[1].Directional);

        // But BOTH views bind and declare the map. The caster-less view's own group holds the
        // real map, frame globally, and its shading samples it whether or not its scene casts,
        // so an undeclared read would run against layers still held as attachments.
        Assert.True(info[0].MapBound);
        Assert.True(info[1].MapBound);

        // Both scenes' spot casters got entries, and each view offsets by its scene's base.
        ReadOnlySpan<GpuLocalShadow> entries = frame.LocalShadowEntries;
        Assert.Equal(2, entries.Length);
        Assert.Equal(0u, info[0].LocalEntryBase);
        Assert.Equal(1u, info[1].LocalEntryBase);

        // Distinct tiles, from the global counters, and neither entry is degenerate.
        Assert.NotEqual(entries[0].AtlasScaleBias.Z, entries[1].AtlasScaleBias.Z);
        Assert.True(entries[0].AtlasScaleBias.X > 0.0f);
        Assert.True(entries[1].AtlasScaleBias.X > 0.0f);
    }

    /// TWO VIEWS OF ONE SCENE share its context, so its casters are laid out once and both
    /// views read the same base.
    [Fact]
    public void TwoViewsOfOneSceneShareItsContext()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);
        AddSpotCaster(scene, new Float3(7, 3, 2));
        DirectionalShadow directional = new DirectionalShadow
        {
            Direction = Normalized(new Float3(0.3f, -1.0f, 0.2f)),
            Valid = true,
        };

        scene.SetDirectionalShadow(directional);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(2, info.Length);
        Assert.True(info[0].Directional);
        Assert.True(info[1].Directional);

        // The SAME scene, so the same context and the same base.
        Assert.Equal(0u, info[0].LocalEntryBase);
        Assert.Equal(0u, info[1].LocalEntryBase);

        // One caster, laid out once rather than once per view.
        Assert.Equal(1, frame.LocalShadowEntries.Length);
    }

    /// A scene with no caster at all leaves every view unshadowed and the map unbound, rather
    /// than binding a map that was never made.
    [Fact]
    public void ASceneWithNoCasterBindsNoMap()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
            fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(1, info.Length);
        Assert.False(info[0].Directional);
        Assert.False(info[0].MapBound);
        Assert.True(frame.LocalShadowEntries.IsEmpty);
    }

    /// A view's cascades draw only the casters whose shadow can reach it; the scene's caster
    /// list keeps them all, since another view or a local light may need them.
    [Fact]
    public void AViewsCascadesDrawOnlyTheCastersWhoseShadowCanReachIt()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        // The sun straight down over three casters: one in front of the camera, one 55 m behind
        // it (its shadow falls behind it too) and one far above anything a cascade carries a
        // shadow from.
        using ExtractedScene scene = new ExtractedScene();
        Float3[] places =
            [new Float3(0, 0, 0), new Float3(0, 0, 60), new Float3(0, 5000, 0)];
        foreach (Float3 place in places)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Translation(place);
            data.Mesh = cube;
            data.Material = material;
            data.Category = RenderCategories.Opaque;
            data.WorldCenter = place;
            data.WorldRadius = 1.0f;
        }

        DirectionalShadow directional = new DirectionalShadow
        {
            Direction = new Float3(0, -1, 0),
            Valid = true,
        };

        scene.SetDirectionalShadow(directional);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.Equal(3, frame.ShadowCasterCount(scene));
        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(1, info.Length);
        Assert.True(info[0].Directional);

        // Only the caster whose shadow it can see.
        Assert.Equal(1u, info[0].DirectionalCasters);

        // The scene lies within a few metres of the camera along its view: the nearer cascades
        // hold it, the furthest slices are past it and draw nothing.
        Assert.True(info[0].CascadesWithReceivers >= 1);
        Assert.True(info[0].CascadesWithReceivers < ShadowCascades.Count);

        // Turned to the sky from just above them, the view keeps none of the casters below it.
        camera.View = Float4x4.LookAtRH(new Float3(0, 3, 0), new Float3(0, 4, 0),
            new Float3(0, 0, -1));
        camera.Position = new Float3(0, 3, 0);
        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        info = frame.ViewShadowInfo;
        Assert.Equal(1, info.Length);

        // A view turned to the sky keeps none.
        Assert.Equal(0u, info[0].DirectionalCasters);
    }

    /// Each cascade draws only the casters whose shadow lands on its slice. A camera looking
    /// down -Z over 100 m, the sun straight down: a caster 5 m in front shadows the first slice
    /// alone, one 65 m out the last alone, so each is drawn into its own cascade, not all four.
    [Fact]
    public void EachCascadeDrawsOnlyTheCastersWhoseShadowLandsOnItsSlice()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);
        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        using ExtractedScene scene = new ExtractedScene();
        _ = AddCaster(scene, cube, material, new Float3(0, 0, 0), 1.0f);
        _ = AddCaster(scene, cube, material, new Float3(0, 0, -60), 1.0f);
        DirectionalShadow directional = new DirectionalShadow
        {
            Direction = new Float3(0, -1, 0),
            Valid = true,
        };

        scene.SetDirectionalShadow(directional);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(1, info.Length);
        Assert.Equal(2u, info[0].DirectionalCasters);

        // The near one, then the far one.
        Assert.Equal(1u, info[0].CascadeCasters[0]);
        Assert.Equal(0u, info[0].CascadeCasters[1]);
        Assert.Equal(0u, info[0].CascadeCasters[2]);
        Assert.Equal(1u, info[0].CascadeCasters[3]);
    }

    /// A shadow ends at the ground's box, not its sphere. A flat ground 200 m across (it casts
    /// nothing) and a grass tuft on it about 40 m ahead of a camera looking down over it, the
    /// sun shining away from the camera. The ground's sphere reaches 141 m below it, its box
    /// 0.1 m: swept to the sphere's bottom, the tuft's shadow would run deep into the furthest
    /// cascade; to the box's, it stays in its own slice.
    [Fact]
    public void AShadowEndsAtTheGroundsBoxNotItsSphere()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using ShadowSystem shadows = new ShadowSystem(fixture.Device!, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            shadows);
        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();

        Float3 eye = new Float3(0.0f, 30.0f, 0.0f);
        Float3 forward = Normalized(new Float3(0.0f, -0.563f, -0.826f));
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData ground = AddCaster(scene, cube, material, new Float3(0, 0, 0),
            Length(new Float3(100.0f, 0.1f, 100.0f)));
        ground.CastShadows = false;
        ground.WorldBounds = new AABB(new Float3(-100.0f, -0.1f, -100.0f),
            new Float3(100.0f, 0.1f, 100.0f));
        Float3 tuft = eye + (forward * 35.0f);
        tuft.Y = 0.5f;
        _ = AddCaster(scene, cube, material, tuft, 0.5f);
        DirectionalShadow directional = new DirectionalShadow
        {
            Direction = Normalized(new Float3(-0.55f, -0.62f, -0.56f)),
            Valid = true,
        };

        scene.SetDirectionalShadow(directional);

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(eye, eye + forward, new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 200.0f),
            FarZ = 200.0f,
            Position = eye,
        };

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        ReadOnlySpan<ViewShadowDebug> info = frame.ViewShadowInfo;
        Assert.Equal(1, info.Length);
        Assert.Equal(1u, info[0].DirectionalCasters);

        // Its slice: about 40 m out, and not the furthest.
        Assert.Equal(1u, info[0].CascadeCasters[1]);
        Assert.Equal(0u, info[0].CascadeCasters[3]);
    }

    private static void AddCube(ExtractedScene scene, StaticMesh mesh, Material material)
    {
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Mesh = mesh;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.WorldRadius = 1.0f;
    }

    private static void AddSpotCaster(ExtractedScene scene, Float3 position)
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            Type = 2,
            PositionWS = position,
            DirectionWS = new Float3(0, -1, 0),
            Range = 10.0f,
            OuterAngle = 0.8f,
        };

        scene.AddLocalShadowCaster(caster);
    }

    private static Material MakeLitMaterial() =>
        new MaterialBuilder("lit").Shader("forward").VertexLayout(VertexLayoutType.Mesh)
            .Build();

    private static MeshRenderData AddCaster(ExtractedScene scene, StaticMesh mesh,
        Material material, Float3 place, float radius)
    {
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Translation(place);
        data.Mesh = mesh;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.WorldCenter = place;
        data.WorldRadius = radius;
        return data;
    }
}
