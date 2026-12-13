using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.TestSupport;

namespace Terrain.Tests;

/// Renders one terrain scene through the whole frame chain on a real device and measures the
/// pixels that came out.
internal static class TerrainProbeRenderer
{
    public const uint Size = 256;

    /// The levels the manager ships, descending by coverage.
    private static readonly float[] DefaultThresholds =
        [1.0f, 0.25f, 0.08f, 0.03f, 0.012f, 0.005f, 0.002f];

    public static TerrainProbe Render(TerrainProbeFixture fixture, TerrainProbeConfig config)
    {
        TerrainProbe probe = new TerrainProbe();

        IDevice device = fixture.Device!;
        using TerrainRenderer renderer = new TerrainRenderer(device, fixture.Shaders!, 2);
        if (renderer.Initialize().IsError)
        {
            return probe;
        }

        renderer.SetSkirtsEnabled(config.Skirts);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);

        // Stood up beside the frame rather than conditionally, so the frame is torn down
        // before it whatever the case asked for. Handing the frame null is what leaves a run
        // with no cascade at all, which is the control every shadow claim is read against.
        using ShadowSystem shadows = new ShadowSystem(device, 2);
        if (ShadowSystem.Initialize().IsError)
        {
            return probe;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null,
            config.Shadows ? shadows : null);

        Diligent.Heightfield.Heightfield terrain = config.Terrain!;
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(terrain, chunks);

        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), TerrainChunks.ChunksPerSide(terrain.Size));

        // The caches own the GPU objects they build, so each is cleared before the device dies:
        // a `try` where the Beef deferred, since a case may leave early at any of these steps.
        TerrainHeightTextureCache heightCache = new TerrainHeightTextureCache();
        TerrainHoledMeshCache holedCache = new TerrainHoledMeshCache();
        TerrainHoleTextureCache holeCache = new TerrainHoleTextureCache();

        try
        {
            TextureViewHandle heightView = heightCache.GetOrCreate(device, terrain, 1);
            if (!heightView.IsValid)
            {
                return probe;
            }

            // A cut grid's holed chunks carry their own index buffers, and the mask the HOLES
            // pixel shaders cut the rim against. Both empty for a solid grid.
            ReadOnlySpan<HoledChunkMesh> holed = holedCache.GetOrBuild(device, terrain,
                CollectionsMarshal.AsSpan(chunks), 1);
            TextureViewHandle holeView = (config.HoleMask && terrain.HasHoles)
                ? holeCache.GetOrCreate(device, terrain, 1)
                : TextureViewHandle.Invalid;

            using ExtractedScene scene = new ExtractedScene();
            scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
            scene.SetShadowSettings(new SceneShadowSettings(800.0f, 0.5f, 20.0f));

            if (config.ToLight.HasValue)
            {
                GpuLight sun = new GpuLight
                {
                    Type = 0.0f,
                    DirectionWS = config.ToLight.Value * -1.0f,
                    Color = new Float3(1.0f, 1.0f, 1.0f),
                    Intensity = 1.0f,
                };

                scene.AddLight(sun);

                // The cascade is built from the scene's DECLARED directional shadow, not from
                // the light list: a sun alone lights the scene but casts nothing.
                if (config.Shadows)
                {
                    DirectionalShadow shadow = new DirectionalShadow
                    {
                        Direction = config.ToLight.Value * -1.0f,
                        Valid = true,
                    };

                    scene.SetDirectionalShadow(shadow);
                }
            }

            TerrainRenderData data = scene.Add<TerrainRenderData>();
            data.Category = RenderCategories.Opaque;
            data.RendererId = renderer.RendererId;
            data.Chunks = chunks.ToArray();
            data.ChunkCount = (uint)chunks.Count;
            data.Nodes = tree.Nodes.ToArray();
            data.NodeCount = (uint)tree.Nodes.Length;
            data.HeightView = heightView;
            if (!holed.IsEmpty)
            {
                data.HoledMeshes = holed.ToArray();
                data.HoledMeshCount = (uint)holed.Length;
            }

            data.HoleView = holeView;
            data.ChunkToWorld = config.ChunkToWorld;
            data.GridSize = terrain.Size;
            data.WorldSizeXZ = terrain.WorldSize;
            data.MinY = terrain.MinY;
            data.MaxY = terrain.MaxY;

            float[] thresholds = ((config.Thresholds != null) && (config.Thresholds.Length != 0))
                ? config.Thresholds
                : DefaultThresholds;
            int count = System.Math.Min(thresholds.Length, TerrainRenderData.MaxLodThresholds);
            for (int i = 0; i < count; i++)
            {
                data.Thresholds[i] = thresholds[i];
            }

            data.ThresholdCount = (uint)count;

            data.WeightView = config.WeightView;
            data.IndexView = config.IndexView;
            data.BaseAlbedoView = config.BaseAlbedoView;
            data.BaseNormalView = config.BaseNormalView;
            data.BaseOrmView = config.BaseOrmView;
            data.BaseTileScale = config.BaseTileScale;
            data.PaletteArrayView = config.PaletteArrayView;
            data.NormalArrayView = config.NormalArrayView;
            data.OrmArrayView = config.OrmArrayView;
            data.HeightArrayView = config.HeightArrayView;
            data.MaskArrayView = config.MaskArrayView;
            data.HeightBlendContrast = config.HeightBlendContrast;
            data.TileScaleBuffer = config.TileScaleBuffer;
            data.TileScaleGeneration = config.TileScaleGeneration;
            data.PaletteCount = config.PaletteCount;

            data.WorldCenter = new Float3(0.0f, 0.5f * (terrain.MaxY + terrain.MinY), 0.0f);
            data.WorldRadius = Diligent.Core.Math.Length(terrain.WorldSize)
                + (terrain.MaxY - terrain.MinY);

            ViewCamera camera = new ViewCamera
            {
                View = Float4x4.LookAtRH(config.Eye, config.Target, config.Up),
                Projection = Float4x4.PerspectiveFovRH(config.Fov, 1.0f, 1.0f, 4000.0f),
                Position = config.Eye,
            };

            TextureDesc textureDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = Size,
                Height = Size,
                Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
                Label = "terrain.probe.target",
            };

            if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
            {
                return probe;
            }

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            TextureViewHandle targetView = TextureViewHandle.Invalid;
            ICommandPool? pool = null;
            IFence? fence = null;

            try
            {
                if (!device.CreateTextureView(target, viewDesc).TryGetValue(out targetView))
                {
                    return probe;
                }

                if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out pool))
                {
                    return probe;
                }

                if (!device.CreateFence(0).TryGetValue(out fence))
                {
                    return probe;
                }

                IQueue? queue = device.GetQueue(QueueType.Graphics);
                if (queue == null)
                {
                    return probe;
                }

                ViewSettings settings = new ViewSettings
                {
                    Clear = config.Clear,
                    TargetTexture = target,
                    TargetFinalState = ResourceState.CopySrc,
                };

                settings.Post.BloomEnabled = false;

                for (uint i = 0; i < 2; i++)
                {
                    if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                    {
                        return probe;
                    }

                    settings.TargetCurrentState = (i == 0)
                        ? ResourceState.Undefined
                        : ResourceState.CopySrc;

                    frame.Begin(encoder, i % 2);
                    _ = frame.AddView(scene, camera, settings, targetView,
                        TextureFormat.RGBA8Unorm, Size, Size);
                    frame.End();

                    ICommandBuffer? commandBuffer = encoder.Finish();
                    if (commandBuffer == null)
                    {
                        pool.DestroyEncoder(ref encoder);
                        return probe;
                    }

                    ICommandBuffer[] buffers = [commandBuffer];
                    queue.Submit(buffers, fence, (ulong)i + 1);
                    _ = fence.Wait((ulong)i + 1, ulong.MaxValue);
                    pool.DestroyEncoder(ref encoder);
                }

                CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
                if (!image.Valid)
                {
                    return probe;
                }

                Measure(image, probe);
                device.WaitIdle();
                return probe;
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
        finally
        {
            holeCache.Clear(device);
            holedCache.Clear(device);
            heightCache.Clear(device);
        }
    }

    private static void Measure(CapturedImage image, TerrainProbe probe)
    {
        const uint BandWidth = Size / TerrainProbe.Bands;

        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                Span<byte> p = image.At(x, y);
                double luma = (double)p[0] + p[1] + p[2];
                probe.Total += luma;
                if (luma > 30.0)
                {
                    probe.Filled++;
                }

                if (x < (Size / 2))
                {
                    probe.LeftLuma += luma;
                    probe.LeftR += p[0];
                    probe.LeftG += p[1];
                    probe.LeftB += p[2];
                }
                else
                {
                    probe.RightLuma += luma;
                    probe.RightR += p[0];
                    probe.RightG += p[1];
                    probe.RightB += p[2];
                }

                if (y < (Size / 2))
                {
                    probe.TopLuma += luma;
                }
                else
                {
                    probe.BottomLuma += luma;
                }

                // The centre block, which a cut at the grid's middle empties.
                if ((x >= ((Size / 2) - 8)) && (x < ((Size / 2) + 8))
                    && (y >= ((Size / 2) - 8)) && (y < ((Size / 2) + 8)))
                {
                    probe.CenterLuma += luma;
                }

                // The flat ground either side of a central ridge, leaving the ridge stripe and
                // the rim out of both.
                float fx = (float)x / Size;
                if ((fx > 0.12f) && (fx < 0.38f))
                {
                    probe.LeftGround += luma;
                }
                else if ((fx > 0.62f) && (fx < 0.88f))
                {
                    probe.RightGround += luma;
                }

                // The band centres, clear of the boundaries where bands blend and of the rim.
                if ((y >= (Size / 4)) && (y < (Size * 3 / 4)))
                {
                    uint band = System.Math.Min(x / BandWidth, TerrainProbe.Bands - 1);
                    uint within = x - (band * BandWidth);
                    if ((within >= (BandWidth / 4)) && (within < (BandWidth * 3 / 4)))
                    {
                        probe.BandR[(int)band] += p[0];
                        probe.BandG[(int)band] += p[1];
                        probe.BandB[(int)band] += p[2];
                    }
                }
            }
        }

        probe.Valid = true;
    }
}
