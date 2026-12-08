using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RenderGraph;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The post chain: which passes a view's own settings put into the graph.
///
/// These read the declared pass list rather than any pixel, which is exactly what a null
/// device can answer, and it is the part that goes wrong: a pass silently not declared looks
/// identical to one that ran and did nothing.
public sealed class RenderPostChainTests
{
    /// Without a tone map the forward writes the target directly, so there is no separate
    /// resolve at all: the chain is the forward, the sky and the blended pass.
    [Fact]
    public void WithoutAToneMapTheForwardWritesTheTarget()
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
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
            fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.True(Declared(frame, "depth.prepass"));
        Assert.True(Declared(frame, "forward"));
        Assert.True(Declared(frame, "transparent"));
        Assert.False(Declared(frame, "tonemap"));
    }

    /// With one, the forward renders high range into a transient and the tone map resolves it,
    /// so both are declared and in that order.
    [Fact]
    public void AToneMapAddsItsOwnResolve()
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

        using TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(tonemap.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, tonemap);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
            fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.True(Declared(frame, "forward"));
        Assert.True(Declared(frame, "tonemap"));
    }

    /// The bounce is OFF by default and declares nothing; turning the view's own flag on
    /// declares its whole chain, the prefilter, the trace, the blur and the resolve.
    [Fact]
    public void TheBounceIsDeclaredOnlyWhenTheViewAsksForIt()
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

        using TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(tonemap.Initialize().IsOk);
        using SsgiPass ssgi = new SsgiPass(fixture.Device!, fixture.Shaders!);
        Assert.True(ssgi.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, tonemap);
        frame.SetSsgi(ssgi);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.False(Declared(frame, "ssgi.trace"));

        ViewSettings settings = new ViewSettings();
        settings.Post.SsgiEnabled = true;

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        Assert.True(Declared(frame, "ssgi.down"));
        Assert.True(Declared(frame, "ssgi.trace"));
        Assert.True(Declared(frame, "ssgi.blur"));
        Assert.True(Declared(frame, "ssgi.resolve"));
    }

    /// The eye adaptation's measurement is a pass of its own, one per view, and it survives
    /// consecutive frames: its groups are keyed per view AND frame because the adapted value
    /// ping pongs, and a slot keyed on the view alone would free a set the previous frame is
    /// still reading.
    [Fact]
    public void TheEyeAdaptationMeasuresOncePerViewEveryFrame()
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

        using TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(tonemap.Initialize().IsOk);
        using ExposurePass exposure = new ExposurePass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(exposure.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, tonemap,
            null, null, null, null, null, null, null, exposure);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        ViewSettings settings = new ViewSettings();
        settings.Post.AutoExposure = true;

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        // Four consecutive frames over two views, which cycles the frame slots twice. The
        // first frame snaps to the measured value; the rest ease from the last frame.
        scene.SetSceneSerial(1);
        for (uint f = 0; f < 4; f++)
        {
            frame.Begin(fixture.Encoder, f % 2);
            _ = frame.AddView(scene, camera, settings, fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            _ = frame.AddView(scene, camera, settings, fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            frame.End();

            Assert.Equal(2, DeclaredCount(frame, "exposure.measure"));
            Assert.Equal(f == 0, exposure.Snapped(0));
        }

        // Another scene in the same view (a level loaded) snaps again instead of easing from
        // the last scene's exposure (a dim and brighten at every level start), then eases as
        // before.
        scene.SetSceneSerial(2);
        for (uint f = 4; f < 6; f++)
        {
            frame.Begin(fixture.Encoder, f % 2);
            _ = frame.AddView(scene, camera, settings, fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            frame.End();
            Assert.Equal(f == 4, exposure.Snapped(0));
        }
    }

    /// A snapshot is pooled across scenes, so a reset forgets which scene it was extracted
    /// from.
    [Fact]
    public void ASnapshotResetForgetsItsScene()
    {
        using ExtractedScene snapshot = new ExtractedScene();
        snapshot.SetSceneSerial(7);
        Assert.Equal(7ul, snapshot.SceneSerial);
        snapshot.Reset();
        Assert.Equal(0ul, snapshot.SceneSerial);
    }

    /// A named graph texture appends a blit over the view's own rectangle, and the read is a
    /// REAL edge, so the aliasing keeps that transient alive as far as the blit.
    [Fact]
    public void ANamedResourceAppendsTheDebugBlit()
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

        using TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(tonemap.Initialize().IsOk);
        using DebugBlitPass debugBlit = new DebugBlitPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(debugBlit.Initialize().IsOk);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, tonemap,
            null, null, null, null, null, null, null, null, debugBlit);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        // Nothing asked for, so nothing is blitted.
        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.False(Declared(frame, "debug.blit"));

        // A resource the frame really declares.
        ViewDebugView debug = new ViewDebugView
        {
            Resource = "forward.normal",
        };

        ViewSettings settings = new ViewSettings
        {
            Debug = debug,
        };

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.True(Declared(frame, "debug.blit"));

        // A name nothing declares blits nothing, rather than blitting whatever was nearest.
        ViewDebugView missing = new ViewDebugView
        {
            Resource = "nothing.at.all",
        };

        settings.Debug = missing;

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.False(Declared(frame, "debug.blit"));
    }

    /// A SEMANTIC debug view shows the term the shading encoded into the scene, so it blits
    /// the raw high range image, and only where there IS one: without a tone map the forward
    /// wrote the final target and there is nothing to blit from.
    [Fact]
    public void ASemanticViewBlitsOnlyOnTheToneMappedPath()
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

        using DebugBlitPass debugBlit = new DebugBlitPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(debugBlit.Initialize().IsOk);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MakeLitMaterial();
        using ExtractedScene scene = new ExtractedScene();
        AddCube(scene, cube, material);

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();
        ViewDebugView debug = new ViewDebugView
        {
            Semantic = ViewDebugSemantic.Normal,
        };

        ViewSettings settings = new ViewSettings
        {
            Debug = debug,
        };

        // No tone map: nothing to blit from.
        using (RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, null,
            null, null, null, null, null, null, null, null, debugBlit))
        {
            frame.Begin(fixture.Encoder, 0);
            _ = frame.AddView(scene, camera, settings, fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            frame.End();
            Assert.False(Declared(frame, "debug.blit"));
        }

        // With one, the scene image exists and the term is shown from it.
        using (TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2))
        {
            Assert.True(tonemap.Initialize().IsOk);
            using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null,
                tonemap, null, null, null, null, null, null, null, null, debugBlit);
            frame.Begin(fixture.Encoder, 0);
            _ = frame.AddView(scene, camera, settings, fixture.ColorView,
                TextureFormat.BGRA8Unorm, 128, 128);
            frame.End();
            Assert.True(Declared(frame, "debug.blit"));
        }
    }

    /// The bloom pyramid takes the view's level budget (a quality level's bloom tier), at most
    /// the pass's own: a 1024 view halves to seven levels.
    [Fact]
    public void TheBloomPyramidTakesTheViewsLevelBudgetAtMostThePasssOwn()
    {
        // Large enough that the pyramid's own depth (halved down to 8 pixels) passes the pass's
        // cap, so only the cap holds a large budget to its levels.
        using RenderFrameFixture fixture = new RenderFrameFixture(4096, 4096);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        Assert.True(meshRenderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using TonemapPass tonemap = new TonemapPass(fixture.Device!, fixture.Shaders!, 2);
        Assert.True(tonemap.Initialize().IsOk);
        using BloomPass bloom = new BloomPass(fixture.Device!, fixture.Shaders!);
        Assert.True(bloom.Initialize().IsOk);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2, null, tonemap,
            null, null, null, bloom);

        using ExtractedScene scene = new ExtractedScene();

        // High: the full pyramid, then Low, then never past the pass's own.
        Assert.Equal(7, Downs(7));
        Assert.Equal(4, Downs(4));
        Assert.Equal(7, Downs(12));

        int Downs(byte budget)
        {
            ViewSettings settings = new ViewSettings();
            settings.Post.BloomEnabled = true;
            settings.Post.BloomMaxLevels = budget;
            frame.Begin(fixture.Encoder, 0);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), settings,
                fixture.ColorView, TextureFormat.BGRA8Unorm, 4096, 4096);
            frame.End();
            return DeclaredCount(frame, "bloom.down");
        }
    }

    private static bool Declared(RenderFrame frame, string name)
    {
        foreach (RenderGraphPass pass in frame.Graph.Passes)
        {
            if (pass.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static int DeclaredCount(RenderFrame frame, string name)
    {
        int count = 0;
        foreach (RenderGraphPass pass in frame.Graph.Passes)
        {
            if (pass.Name == name)
            {
                count++;
            }
        }

        return count;
    }

    private static Material MakeLitMaterial() =>
        new MaterialBuilder("lit").Shader("forward").VertexLayout(VertexLayoutType.Mesh)
            .Build();

    private static void AddCube(ExtractedScene scene, StaticMesh mesh, Material material)
    {
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Mesh = mesh;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.WorldRadius = 1.0f;
    }
}
