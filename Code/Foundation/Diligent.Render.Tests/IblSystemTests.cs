using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// The environment system's PER SCENE contexts, and when a context rebuilds.
public sealed class IblSystemTests
{
    /// Two scenes with different skies get their own contexts and their own products, and the
    /// generations never collide, coming from ONE counter across every context.
    [Fact]
    public void TwoScenesGetTheirOwnProducts()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using IBLSystem ibl = new IBLSystem(fixture.Device!, fixture.Shaders!);
        Assert.True(ibl.Initialize().IsOk);

        // A view standing in for a cooked image product.
        IDevice device = fixture.Device!;
        TextureHandle texture = device.CreateTexture(
            TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 8, 8, 1, "sky")).Value;
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Label = "IblSystemTests.TwoScenesGetTheirOwnProducts",
            Format = TextureFormat.RGBA8Unorm,
        };

        TextureViewHandle view = device.CreateTextureView(texture, viewDesc).Value;
        try
        {
            using ExtractedScene sceneA = new ExtractedScene();
            using ExtractedScene sceneB = new ExtractedScene();
            Float3 sun = new Float3(0.0f, -1.0f, 0.0f);

            SkySnapshot procedural = new SkySnapshot();
            SkySnapshot image = new SkySnapshot
            {
                Mode = SkyMode.HDREquirect,
                Texture = view,
                TextureUid = 101,
                TextureIsCube = false,
            };

            IblContext? contextA;
            IblContext? contextB;
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                contextA = ibl.Prepare(sceneA, procedural, sun, graph);
                contextB = ibl.Prepare(sceneB, image, sun, graph);
            }

            Assert.NotNull(contextA);
            Assert.NotNull(contextB);
            Assert.NotSame(contextA, contextB);
            Assert.Equal(2, ibl.ContextCount);

            Assert.NotEqual(contextA.ShBuffer, contextB.ShBuffer);
            Assert.NotEqual(contextA.PrefilterView, contextB.PrefilterView);
            Assert.NotEqual(contextA.Generation, contextB.Generation);

            // The untextured sky draws a crisp disc; a textured environment carries its own
            // sun, so drawing one over it would double it.
            Assert.True(contextA.HasSunDisc);
            Assert.False(contextB.HasSunDisc);
        }
        finally
        {
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
        }
    }

    /// In the steady state a scene re-prepares into the SAME context and rebuilds nothing: the
    /// generation is what a downstream cache keys on, so it must not move without cause.
    [Fact]
    public void ASteadySceneRebuildsNothing()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using IBLSystem ibl = new IBLSystem(fixture.Device!, fixture.Shaders!);
        Assert.True(ibl.Initialize().IsOk);

        using ExtractedScene scene = new ExtractedScene();
        Float3 sun = new Float3(0.0f, -1.0f, 0.0f);
        SkySnapshot sky = new SkySnapshot();

        IblContext? context;
        using (Diligent.RenderGraph.RenderGraph graph =
            new Diligent.RenderGraph.RenderGraph(fixture.Device))
        {
            ibl.BeginFrame(graph);
            context = ibl.Prepare(scene, sky, sun, graph);
        }

        Assert.NotNull(context);
        ulong generation = context.Generation;

        // The bake warms up over the first frames, so run past that window before pinning it.
        // Each frame's graph is disposed as its iteration ends, where the Beef held all
        // thirty two to the end of the method: none is compiled, so nothing turns on it.
        for (int i = 0; i < 32; i++)
        {
            using Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(fixture.Device);
            ibl.BeginFrame(graph);
            Assert.Same(context, ibl.Prepare(scene, sky, sun, graph));
        }

        Assert.Equal(generation, context.Generation);
    }

    /// A scene's sky texture changing rebuilds THAT scene's environment and no other. The
    /// change is detected by the product's identity, never by its address: a reload frees the
    /// old one and the allocator hands the replacement the same address.
    [Fact]
    public void OnlyTheSceneWhoseSkyChangedRebuilds()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using IBLSystem ibl = new IBLSystem(fixture.Device!, fixture.Shaders!);
        Assert.True(ibl.Initialize().IsOk);

        IDevice device = fixture.Device!;
        TextureHandle texture = device.CreateTexture(
            TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 8, 8, 1, "sky")).Value;
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Label = "IblSystemTests.OnlyTheSceneWhoseSkyChangedRebuilds",
            Format = TextureFormat.RGBA8Unorm,
        };

        TextureViewHandle view = device.CreateTextureView(texture, viewDesc).Value;
        try
        {
            using ExtractedScene sceneA = new ExtractedScene();
            using ExtractedScene sceneB = new ExtractedScene();
            Float3 sun = new Float3(0.0f, -1.0f, 0.0f);

            SkySnapshot procedural = new SkySnapshot();
            SkySnapshot image = new SkySnapshot
            {
                Mode = SkyMode.HDREquirect,
                Texture = view,
                TextureUid = 101,
            };

            // A context that bakes in a frame declares one prefilter pass per mip and face.
            const int Bake = IBLSystem.PrefilterMips * 6;

            IblContext? contextA;
            IblContext? contextB;
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                contextA = ibl.Prepare(sceneA, procedural, sun, graph);
                contextB = ibl.Prepare(sceneB, image, sun, graph);
                Assert.Equal(2 * Bake, PrefilterPasses(graph));
            }

            Assert.NotNull(contextA);
            Assert.NotNull(contextB);

            // The products bake once: the next frame bakes nothing (a rebake in each startup
            // frame made every game's first seconds crawl on a phone).
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, sun, graph);
                _ = ibl.Prepare(sceneB, image, sun, graph);
                Assert.Equal(0, PrefilterPasses(graph));
            }

            ulong generationB = contextB.Generation;

            // The sun moves. The image sky carries its own sun and never bakes for it; the
            // procedural one bakes once the sun has turned past the threshold, not for a
            // sliver of a degree.
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                // About 0.06 degrees.
                Float3 nudged = Normalized(new Float3(0.001f, -1.0f, 0.0f));
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, nudged, graph);
                _ = ibl.Prepare(sceneB, image, nudged, graph);
                Assert.Equal(0, PrefilterPasses(graph));
                Assert.Equal(nudged.X, contextA.SunDir.X);
            }

            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                Float3 turned = Normalized(new Float3(0.5f, -1.0f, 0.0f));
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, turned, graph);
                _ = ibl.Prepare(sceneB, image, turned, graph);

                // The procedural sky alone.
                Assert.Equal(Bake, PrefilterPasses(graph));
            }

            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, sun, graph);
                _ = ibl.Prepare(sceneB, image, sun, graph);

                // Back again: the procedural sky bakes once more.
                Assert.Equal(Bake, PrefilterPasses(graph));
            }

            Assert.Equal(generationB, contextB.Generation);
            ulong generationA = contextA.Generation;

            // The SAME view, but a different product behind it.
            image.TextureUid = 102;
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, sun, graph);
                _ = ibl.Prepare(sceneB, image, sun, graph);
                Assert.Equal(Bake, PrefilterPasses(graph));
            }

            Assert.Equal(generationA, contextA.Generation);
            Assert.True(contextB.Generation > generationB);

            // Another environment resolution (a quality level's): each context remakes its
            // prefiltered cube at it, destroying the old one (the device keeps it while frames
            // in flight sample it), and bakes once more; then rests.
            TextureViewHandle oldA = contextA.PrefilterView;
            TextureViewHandle oldB = contextB.PrefilterView;
            Assert.Equal(256u, device.Describe(device.TextureOf(contextA.PrefilterView))!
                .Value.Width);
            ibl.SetPrefilterResolution(128);
            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                Assert.Same(contextA, ibl.Prepare(sceneA, procedural, sun, graph));
                Assert.Same(contextB, ibl.Prepare(sceneB, image, sun, graph));
                Assert.Equal(2 * Bake, PrefilterPasses(graph));
            }

            Assert.Equal(128u, device.Describe(device.TextureOf(contextA.PrefilterView))!
                .Value.Width);
            Assert.Equal(128u, device.Describe(device.TextureOf(contextB.PrefilterView))!
                .Value.Width);

            // Each context's old cube view is gone.
            Assert.False(device.IsLive(oldA));
            Assert.False(device.IsLive(oldB));

            using (Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device))
            {
                ibl.BeginFrame(graph);
                _ = ibl.Prepare(sceneA, procedural, sun, graph);
                _ = ibl.Prepare(sceneB, image, sun, graph);
                Assert.Equal(0, PrefilterPasses(graph));
            }
        }
        finally
        {
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
        }
    }

    /// The prefilter passes a frame's graph declares.
    private static int PrefilterPasses(Diligent.RenderGraph.RenderGraph graph)
    {
        int count = 0;
        foreach (RenderGraphPass pass in graph.Passes)
        {
            if (pass.Name == "ibl.prefilter")
            {
                count++;
            }
        }

        return count;
    }
}
