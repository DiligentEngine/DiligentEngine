using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// Splat driven grass, accepted at the texel on a real device: it draws on the painted half
/// only, thins with distance through the fade prefix, and disappears beyond the fade.
///
/// This is also what catches a region offset a backend refuses: the instanced sets go through
/// the mesh renderer's persistent buffer, whose per region slices have to meet every
/// backend's storage buffer alignment.
public class VegetationPixelProbeTests
{
    private const uint Size = 256;

    /// Two by two chunks.
    private const int Grid = 129;

    /// Centred on the origin.
    private const float World = 128.0f;

    /// A THEORY where the Beef looped the backends inside one case, so a box with two of the
    /// three says which one failed.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void GrassDrawsOnThePaintedHalfOnlyAndThinsWithDistance(ProbeBackend kind)
    {
        using VegetationProbeFixture fixture = new VegetationProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // Near: the view origin sits over the terrain, so every chunk is inside the fade's
        // start and draws in full.
        Probe near = new Probe();
        RenderGrass(fixture, new Float3(0.0f, 20.0f, 0.0f), 100.0f, 200.0f, near);
        Assert.True(near.Valid, $"{kind}: rendered");

        // The two painted chunks; the other two scatter to nothing.
        Assert.Equal(2, near.SetsEmitted);
        Assert.True(near.PaintedGreen > 200, $"{kind}: dense grass on the painted half");
        Assert.Equal(0u, near.UnpaintedGreen);
        Assert.True(near.TotalGreen > 2000, $"{kind}: grass over a real area");

        // Far: the origin is inside the fade, so the prefix thins the sets and fewer texels
        // come back green, but not none.
        Probe far = new Probe();
        RenderGrass(fixture, new Float3(0.0f, 300.0f, 0.0f), 100.0f, 400.0f, far);
        Assert.True(far.Valid, $"{kind}: far rendered");
        Assert.Equal(2, far.SetsEmitted);
        Assert.True(far.TotalGreen > 0, $"{kind}: far still draws");
        Assert.True(far.TotalGreen < (near.TotalGreen * 3 / 4), $"{kind}: the fade thinned it");
        Assert.Equal(0u, far.UnpaintedGreen);

        // Beyond the fade's end nothing is emitted and nothing draws.
        Probe gone = new Probe();
        RenderGrass(fixture, new Float3(0.0f, 300.0f, 0.0f), 40.0f, 80.0f, gone);
        Assert.True(gone.Valid, $"{kind}: gone rendered");
        Assert.Equal(0, gone.SetsEmitted);
        Assert.Equal(0u, gone.TotalGreen);
    }

    private static Diligent.Heightfield.Heightfield MakeFlat()
    {
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(Grid,
            new Float2(World, World), 0.0f, 10.0f);
        ushort sample = grid.WorldYToSample(0.0f);
        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                grid.SetSample(x, z, sample);
            }
        }

        return grid;
    }

    /// Palette layer nought one hot on one half, base on the other.
    private static SplatWeights MakeHalfSplat()
    {
        const int N = 64;
        SplatWeights sw = new SplatWeights(N, N);
        Span<byte> idx = sw.Indices;
        Span<byte> wts = sw.Weights;
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < (N / 2); x++)
            {
                int at = sw.TexelOffset(x, y);
                idx[at + 0] = 0;
                wts[at + 0] = 255;
            }
        }

        sw.BumpVersion();
        return sw;
    }

    private static ViewCamera TopDown()
    {
        Float3 position = new Float3(0.0f, 90.0f, 0.0f);
        return new ViewCamera
        {
            Position = position,
            View = Float4x4.LookAtRH(position, new Float3(0.0f, 0.0f, 0.0f),
                new Float3(0.0f, 0.0f, 1.0f)),
            Projection = Float4x4.PerspectiveFovRH(1.2f, 1.0f, 1.0f, 1000.0f),
            FarZ = 1000.0f,
        };
    }

    /// The view pixel, y down, a world point lands on.
    private static void PixelOf(ViewCamera camera, Float3 world, out uint px, out uint py)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f) * camera.ViewProjection;
        float ndcX = clip.X / clip.W;
        float ndcY = clip.Y / clip.W;
        px = (uint)Clamp(((ndcX * 0.5f) + 0.5f) * Size, 0.0f, Size - 1);
        py = (uint)Clamp((0.5f - (ndcY * 0.5f)) * Size, 0.0f, Size - 1);
    }

    /// Renders the grass layer with the manager's fade evaluated from a view origin.
    private static void RenderGrass(VegetationProbeFixture fixture, Float3 viewOrigin,
        float fadeStart, float fadeEnd, Probe outProbe)
    {
        IDevice device = fixture.Device!;
        using PipelineStateCache psoCache = new PipelineStateCache(fixture.Shaders!, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, fixture.Shaders!, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(device, registry, 2);

        // The scene: a flat terrain with the half splat, and one grass layer under it.
        using Scene world = new Scene();
        TerrainScene.AddTerrainSceneManagers(world);
        VegetationScene.AddVegetationSceneManagers(world);
        TerrainVegetationComponentManager manager =
            world.GetSystem<TerrainVegetationComponentManager>()!;
        manager.SetBuildBudget(100);

        TerrainResource resource = new TerrainResource();
        resource.Heightfield.SetDirect(MakeFlat());
        resource.Weights.SetDirect(MakeHalfSplat());

        EntityHandle terrain = world.CreateEntity("terrain");
        world.GetSystem<TerrainComponentManager>()!.Add(terrain).Terrain.SetDirect(resource);

        StaticMesh tuft = Primitives.Cube(1.0f);
        Material green = MaterialPresets.CreatePbr("grass",
            new Float4(0.1f, 0.9f, 0.1f, 1.0f), 0.0f, 0.9f);

        _ = manager.Add(terrain);
        ProceduralVegetationLayer layer = new ProceduralVegetationLayer
        {
            Name = "Grass",
            Placement = VegetationPlacement.Splat,
            SplatLayer = 0,
            Density = 0.5f,
            MaxSlopeDegrees = 90.0f,
            FadeStart = fadeStart,
            FadeEnd = fadeEnd,
        };

        layer.Mesh.SetDirect(tuft);
        Ref<Material> greenRef = new Ref<Material>(Guid.Empty);
        greenRef.SetDirect(green);
        layer.Materials.Add(greenRef);
        manager.Get(terrain).ProceduralLayers!.Add(layer);
        world.Start();

        using ExtractedScene snapshot = new ExtractedScene();
        snapshot.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
        snapshot.SetViewOrigin(viewOrigin);
        manager.ExtractRenderData(snapshot);
        outProbe.SetsEmitted = snapshot.Size;

        ViewCamera camera = TopDown();

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "vegetation.probe.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return;
        }

        TextureViewHandle targetView = TextureViewHandle.Invalid;
        ICommandPool? pool = null;
        IFence? fence = null;

        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            if (!device.CreateTextureView(target, viewDesc).TryGetValue(out targetView))
            {
                return;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out pool))
            {
                return;
            }

            if (!device.CreateFence(0).TryGetValue(out fence))
            {
                return;
            }

            IQueue? queue = device.GetQueue(QueueType.Graphics);
            if (queue == null)
            {
                return;
            }

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = Diligent.RHI.ResourceState.CopySrc,
            };

            settings.Post.TaaEnabled = false;
            settings.Post.BloomEnabled = false;

            for (uint i = 0; i < 2; i++)
            {
                if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return;
                }

                settings.TargetCurrentState = (i == 0)
                    ? Diligent.RHI.ResourceState.Undefined
                    : Diligent.RHI.ResourceState.CopySrc;

                frame.Begin(encoder, i % 2);
                _ = frame.AddView(snapshot, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();

                ICommandBuffer? commandBuffer = encoder.Finish();
                if (commandBuffer == null)
                {
                    pool.DestroyEncoder(ref encoder);
                    return;
                }

                ICommandBuffer[] buffers = [commandBuffer];
                queue.Submit(buffers, fence, (ulong)i + 1);
                _ = fence.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            Assert.True(image.Valid);

            PixelOf(camera, new Float3(-32.0f, 0.5f, 0.0f), out uint paintedX, out uint paintedY);
            PixelOf(camera, new Float3(32.0f, 0.5f, 0.0f), out uint unpaintedX,
                out uint unpaintedY);

            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    Span<byte> p = image.At(x, y);
                    bool isGreen = (p[1] > 60) && ((uint)p[1] > ((uint)p[0] + p[2]));
                    if (!isGreen)
                    {
                        continue;
                    }

                    outProbe.TotalGreen++;
                    if (InWindow(x, y, paintedX, paintedY))
                    {
                        outProbe.PaintedGreen++;
                    }

                    if (InWindow(x, y, unpaintedX, unpaintedY))
                    {
                        outProbe.UnpaintedGreen++;
                    }
                }
            }

            outProbe.Valid = true;
            device.WaitIdle();
        }
        finally
        {
            if (fence != null)
            {
                device.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            if (targetView.IsValid)
            {
                device.DestroyTextureView(ref targetView);
            }

            device.DestroyTexture(ref target);
        }
    }

    /// The readout window about a pixel, half a side wide.
    private static bool InWindow(uint x, uint y, uint cx, uint cy)
    {
        const uint HalfWindow = 24;
        return ((x + HalfWindow) >= cx) && (x < (cx + HalfWindow))
            && ((y + HalfWindow) >= cy) && (y < (cy + HalfWindow));
    }

    private sealed class Probe
    {
        public bool Valid;

        /// Green texels in a window around the painted half's centre.
        public uint PaintedGreen;

        /// The same around the unpainted half's centre.
        public uint UnpaintedGreen;

        public uint TotalGreen;

        public int SetsEmitted;
    }
}
