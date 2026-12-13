using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Heightfield;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Terrain.Tests;

/// The terrain draw path end to end on a null device and the real compiler: a heightfield
/// becomes a chunk model and a height texture, then ONE render data item, and a frame is
/// driven over it with the renderer registered on the opaque category.
///
/// A green run also proves the terrain shaders BUILD, since resolving emits nothing at all
/// without a pipeline.
public class TerrainRendererTests
{
    /// The levels the manager ships, descending by coverage.
    private static readonly float[] Thresholds =
        [1.0f, 0.25f, 0.08f, 0.03f, 0.012f, 0.005f, 0.002f];

    [Fact]
    public void VisibleChunksDraw()
    {
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        Heightfield grid = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);
        Assert.Equal(4, chunks.Count);

        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));

        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);

        using ExtractedScene scene = new ExtractedScene();
        TerrainRenderData data = scene.Add<TerrainRenderData>();
        FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);

        // Straight down at the terrain, so all four chunks sit inside the frustum.
        ViewCamera camera = LookingDown();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        Assert.Equal(1, frame.ViewCount);
        frame.End();

        // Draws only appear once the pipeline, and with it the shaders, built AND the resolve
        // picked a level per chunk.
        Assert.Equal(4u, renderer.MaxChunksDrawn);

        // The GPU objects go back to the device before it dies.
        heightCache.Clear(fixture.Device!);
    }

    /// A frame that outgrows the view ring draws everything from the next frame on. The rings
    /// were sized from the allocations that fit, so a full ring stayed full and the terrains
    /// past it never drew. Sixty terrains in one view ask for more view slots (colour and depth
    /// passes each) than the ring starts with.
    [Fact]
    public void AFrameThatOutgrowsTheViewRingDrawsEverythingFromTheNextFrame()
    {
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        Heightfield grid = MakeRampX();
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);
        Assert.Equal(4, chunks.Count);
        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));
        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);

        const uint Terrains = 60;
        using ExtractedScene scene = new ExtractedScene();
        for (uint i = 0; i < Terrains; i++)
        {
            TerrainRenderData data = scene.Add<TerrainRenderData>();
            FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);
        }

        ViewCamera camera = LookingDown();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();
        uint startSlots = renderer.ViewSlotsPerFrame;

        // The first frame ran out.
        Assert.True(renderer.MaxChunksDrawn < (Terrains * 4));

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();
        Assert.True(renderer.ViewSlotsPerFrame > startSlots);

        // Every terrain's every chunk.
        Assert.Equal(Terrains * 4, renderer.MaxChunksDrawn);

        // The GPU objects go back to the device before it dies.
        heightCache.Clear(fixture.Device!);
    }

    [Fact]
    public void NothingDrawsWhenTheTerrainIsOffScreen()
    {
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        Heightfield grid = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);

        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));

        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);

        using ExtractedScene scene = new ExtractedScene();
        TerrainRenderData data = scene.Add<TerrainRenderData>();
        FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);

        // Far away and looking further away, so the whole terrain is outside the frustum.
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(5000.0f, 100.0f, 0.0f),
                new Float3(6000.0f, 100.0f, 0.0f), new Float3(0.0f, 1.0f, 0.0f)),
            Projection = Float4x4.PerspectiveFovRH(1.2f, 1.0f, 1.0f, 2000.0f),
            Position = new Float3(5000.0f, 100.0f, 0.0f),
        };

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        Assert.Equal(0u, renderer.MaxChunksDrawn);
        heightCache.Clear(fixture.Device!);
    }

    [Fact]
    public void ACameraIndependentDepthPassCastsAtTheCoarsestLevel()
    {
        // A local shadow tile has no camera, and must never cast finer than any view shows. A
        // close up camera resolve picks fine levels, which is more indices per draw; the
        // camera independent one has to emit every chunk at the coarsest grid.
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);

        Heightfield grid = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);

        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));

        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);

        TerrainRenderData data = new TerrainRenderData();
        FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);

        DrawItem[] items = [new DrawItem(0, data)];

        // The rings sized, which the frame would otherwise have done.
        renderer.PrepareFrame(64, 0);

        // A light style orthographic projection from above, covering the whole terrain.
        RenderRecordContext context = new RenderRecordContext
        {
            ViewProj = Float4x4.LookAtRH(new Float3(0, 200, 0), new Float3(0, 0, 0),
                new Float3(0, 0, -1)) * Float4x4.OrthographicRH(300.0f, 300.0f, 1.0f, 400.0f),
            DepthFormat = TextureFormat.Depth32Float,
            View = null,
        };

        List<ResolvedDraw> coarse = [];
        renderer.ResolveDepthOnly(context, items, coarse);

        // Two chunks a side, all visible from above.
        Assert.Equal(4, coarse.Count);

        // Every draw takes the SAME, coarsest, index count.
        for (int i = 1; i < coarse.Count; i++)
        {
            Assert.Equal(coarse[0].IndexCount, coarse[i].IndexCount);
        }

        // The same terrain through a CLOSE UP camera resolves finer geometry: at least one
        // draw carries more indices than the camera independent ones.
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(-40.0f, 12.0f, 0.0f),
                new Float3(0.0f, 5.0f, 0.0f), new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 1000.0f),
            Position = new Float3(-40.0f, 12.0f, 0.0f),
        };

        using ExtractedScene empty = new ExtractedScene();
        RenderView view = new RenderView();
        view.Bind(empty, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);

        RenderRecordContext cameraContext = new RenderRecordContext
        {
            View = view,
            ViewMatrix = camera.View,
            ViewProj = camera.ViewProjection,
            DepthFormat = TextureFormat.Depth32Float,
            DepthPrepass = true,
        };

        List<ResolvedDraw> fine = [];
        renderer.ResolveDepthOnly(cameraContext, items, fine);
        Assert.NotEmpty(fine);

        bool anyFiner = false;
        foreach (ResolvedDraw draw in fine)
        {
            if (draw.IndexCount > coarse[0].IndexCount)
            {
                anyFiner = true;
            }
        }

        Assert.True(anyFiner);

        heightCache.Clear(fixture.Device!);
    }

    [Fact]
    public void ForeignItemsInTheSpanAreSkipped()
    {
        // An opaque run can interleave RENDERERS, meshes and terrain sharing one scene. The
        // dispatch groups runs by renderer, but the resolve gates on the id as well: a foreign
        // item that slipped through must be skipped rather than read as a terrain.
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);

        Heightfield grid = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);

        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));

        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);

        TerrainRenderData data = new TerrainRenderData();
        FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);

        ForeignRenderData foreign = new ForeignRenderData
        {
            Category = RenderCategories.Opaque,
            RendererId = (ushort)(renderer.RendererId + 1),
        };

        for (int i = 0; i < 32; i++)
        {
            foreign.Payload[i] = 1.0f;
        }

        DrawItem[] items =
        [
            new DrawItem(0, foreign),
            new DrawItem(0, data),
            new DrawItem(0, foreign),
        ];

        renderer.PrepareFrame(64, 0);

        RenderRecordContext context = new RenderRecordContext
        {
            ViewProj = Float4x4.LookAtRH(new Float3(0, 200, 0), new Float3(0, 0, 0),
                new Float3(0, 0, -1)) * Float4x4.OrthographicRH(300.0f, 300.0f, 1.0f, 400.0f),
            DepthFormat = TextureFormat.Depth32Float,
            View = null,
        };

        List<ResolvedDraw> depthDraws = [];
        renderer.ResolveDepthOnly(context, items, depthDraws);

        // The terrain's four chunks alone; both impostors skipped.
        Assert.Equal(4, depthDraws.Count);

        // The same gate on the colour path.
        RenderRecordContext colorContext = context;
        colorContext.ColorFormat = TextureFormat.RGBA8Unorm;

        List<ResolvedDraw> colorDraws = [];
        renderer.Resolve(colorContext, items, colorDraws);
        Assert.Equal(4, colorDraws.Count);

        heightCache.Clear(fixture.Device!);
    }

    /// In a view with scene-pass MSAA the terrain's prepass and colour pipelines take the
    /// view's sample count. They were always single sampled, so its prepass and colour draws
    /// went into 4x targets through 1x pipelines: no terrain in the view, and a small copy in a
    /// corner.
    [Fact]
    public void InAMultisampledViewItsPrepassAndColourPipelinesTakeTheViewsSamples()
    {
        using TerrainRenderFixture fixture = new TerrainRenderFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        using TerrainRenderer renderer = new TerrainRenderer(fixture.Device!,
            fixture.Shaders!, 2);
        Assert.True(renderer.Initialize().IsOk);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        Heightfield grid = MakeRampX();
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);
        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(grid.Size));
        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TextureViewHandle heightView = heightCache.GetOrCreate(fixture.Device!, grid, 1);
        Assert.True(heightView.IsValid);
        using ExtractedScene scene = new ExtractedScene();
        TerrainRenderData data = scene.Add<TerrainRenderData>();
        FillTerrainRenderData(data, grid, chunks, tree, heightView, renderer.RendererId);

        ViewCamera camera = LookingDown();
        ViewSettings settings = new ViewSettings();
        settings.Post.MsaaSamples = 4;

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, settings, fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();
        Assert.Equal(4u, renderer.MaxChunksDrawn);

        // No shadow system here: the one depth pipeline built is the camera prepass's.
        NullDevice device = (NullDevice)fixture.Device!;
        NullRenderPipeline? color = device.RenderPipelineOf(renderer.ColorPipeline);
        NullRenderPipeline? prepass = device.RenderPipelineOf(renderer.PrepassPipeline);
        Assert.NotNull(color);
        Assert.Equal(4u, color.Multisample.Count);
        Assert.NotNull(prepass);
        Assert.Equal(4u, prepass.Multisample.Count);

        heightCache.Clear(fixture.Device!);
    }

    /// A 129 grid, so two chunks a side, over a 128 by 128 world, rising along positive X.
    private static Heightfield MakeRampX()
    {
        Heightfield grid = new Heightfield(129, new Float2(128.0f, 128.0f), 0.0f, 10.0f);
        for (int z = 0; z < 129; z++)
        {
            for (int x = 0; x < 129; x++)
            {
                grid.SetSample(x, z, (ushort)(x / 128.0f * 65535.0f));
            }
        }

        return grid;
    }

    private static ViewCamera LookingDown() => new ViewCamera
    {
        View = Float4x4.LookAtRH(new Float3(0.0f, 300.0f, 0.1f), new Float3(0.0f, 0.0f, 0.0f),
            new Float3(0.0f, 0.0f, 1.0f)),
        Projection = Float4x4.PerspectiveFovRH(1.2f, 1.0f, 1.0f, 2000.0f),
        Position = new Float3(0.0f, 300.0f, 0.1f),
    };

    /// Fills one whole terrain item, which is what the manager's extract does.
    private static void FillTerrainRenderData(TerrainRenderData data, Heightfield grid,
        List<TerrainChunk> chunks, TerrainQuadtree tree, TextureViewHandle heightView,
        ushort rendererId)
    {
        data.Category = RenderCategories.Opaque;
        data.RendererId = rendererId;
        data.Chunks = chunks.ToArray();
        data.ChunkCount = (uint)chunks.Count;
        data.Nodes = tree.Nodes.ToArray();
        data.NodeCount = (uint)tree.Nodes.Length;
        data.HeightView = heightView;
        data.ChunkToWorld = Float4x4.Identity();
        data.GridSize = grid.Size;
        data.WorldSizeXZ = grid.WorldSize;
        data.MinY = grid.MinY;
        data.MaxY = grid.MaxY;

        for (int i = 0; i < 7; i++)
        {
            data.Thresholds[i] = Thresholds[i];
        }

        data.ThresholdCount = 7;

        data.WorldCenter = new Float3(0.0f, 5.0f, 0.0f);
        data.WorldRadius = 100.0f;
    }

    /// A foreign opaque item from ANOTHER renderer: the base fields sane, the payload floats,
    /// which is what a terrain item's borrowed arrays would misread.
    private sealed class ForeignRenderData : RenderData
    {
        public float[] Payload { get; } = new float[32];
    }
}
