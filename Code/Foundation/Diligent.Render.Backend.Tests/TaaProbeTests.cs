using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// TAA under a moving camera, proven at the pixel on real devices through the full RenderFrame
/// chain. Bright bars on a dark wall; the camera slides sideways exactly one pixel's width a
/// frame, so each frame is the last one shifted a pixel. With exact motion vectors the resolved
/// image moves with the scene and stays as steady as under a still camera; with wrong ones the
/// history lands in the wrong place, the clip throws it away, and the jittered frame shows
/// through (a chase camera's case: steady titles, jittery levels). And with a second view drawn
/// before it on alternate frames (a minimap, a render texture every other frame), the main view
/// keeps its own history by its key, not by its place in the frame's list. And with the camera
/// still and the bars one skinned mesh slid a pixel a frame by its bone, its motion vectors come
/// from last frame's pose, so it resolves as steadily, drawn alone (the single path) or batched.
public sealed class TaaProbeTests
{
    private const uint Size = 128;

    private const float WallDistance = 5.0f;

    /// 60 degrees.
    private const float Fov = 1.0472f;

    /// TAA settles over the first ones.
    private const uint Frames = 32;

    /// The last frames, read back and compared.
    private const uint Kept = 6;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void UnderACameraMovingAPixelAFrameTheResolvedImageMovesWithTheScene(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float still = Stray(fixture, 0.0f, true, new SideView(), 0);
        float moving = Stray(fixture, PixelStep(), true, new SideView(), 1);
        float raw = Stray(fixture, PixelStep(), false, new SideView(), 1);
        Assert.True((still >= 0.0f) && (moving >= 0.0f) && (raw >= 0.0f),
            $"{kind}: rendered");

        // Under a camera moving one pixel a frame, the resolved image moves with the scene
        // nearly as steadily as under a still camera (resampling the history at sub pixel
        // positions costs a little). Dropping history by motion measured in UV made it five
        // times worse: the jitter showed through.
        Assert.True(moving < still * 2.5f,
            $"{kind}: frame to frame stray, TAA still {still}, TAA moving {moving}, no TAA "
            + $"moving {raw}");
    }

    /// The same slide in the left half of the target, one side of a split screen. The motion
    /// vectors are in the view's own uv: read as the whole texture's, the history came from twice
    /// as far and the image smeared.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void InOneHalfOfASplitScreenTheResolvedImageMovesWithTheSceneAsWell(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float still = Stray(fixture, 0.0f, true, new SideView(), 0, 0.0f, false, true);
        float moving = Stray(fixture, PixelStep(), true, new SideView(), 1, 0.0f, false, true);
        Assert.True((still >= 0.0f) && (moving >= 0.0f), $"{kind}: rendered");
        Assert.True(moving < still * 2.5f,
            $"{kind}: split frame to frame stray, TAA still {still}, TAA moving {moving}");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AViewDrawnBeforeTheMainOneOnAlternateFramesLeavesItsHistoryAlone(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float alone = Stray(fixture, 0.0f, true, new SideView(), 0);
        float byOrder = Stray(fixture, 0.0f, true, new SideView(true, false), 0);
        float byKey = Stray(fixture, 0.0f, true, new SideView(true, true), 0);
        Assert.True((alone >= 0.0f) && (byOrder >= 0.0f) && (byKey >= 0.0f),
            $"{kind}: rendered");

        string report = $"{kind}: still TAA stray, alone {alone}, with an alternate frame view "
            + $"before it by order {byOrder}, by key {byKey}";

        // Keyed, the main view keeps its history whatever is drawn before it: as steady as
        // alone.
        Assert.True(byKey < alone + 0.5f, report);

        // By order it alternates between two places, reading the other view's camera and
        // history.
        Assert.True(byOrder > alone * 3.0f, report);
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ALoneSkinnedMeshSlidByItsBoneResolvesAsSteadilyAsACameraSlide(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float still = Stray(fixture, 0.0f, true, new SideView(), 0, 1e-6f);
        float alone = Stray(fixture, 0.0f, true, new SideView(), 1, PixelStep());
        float batched = Stray(fixture, 0.0f, true, new SideView(), 1, PixelStep(), true);
        Assert.True((still >= 0.0f) && (alone >= 0.0f) && (batched >= 0.0f),
            $"{kind}: rendered");

        string report = $"{kind}: skinned bars' stray, still {still}, sliding a pixel a frame "
            + $"alone {alone}, batched with a twin {batched}";

        // As steady as the camera slide by either path: the motion vectors carry last frame's
        // pose. With this frame's pose for last frame's (the single path's old bone base) the
        // bars' motion read as none and the history smeared.
        Assert.True(alone < still * 2.5f, report);
        Assert.True(batched < still * 2.5f, report);
    }

    /// The world width one pixel covers on the wall: one frame's camera step.
    private static float PixelStep() =>
        2.0f * WallDistance * (float)System.Math.Tan(Fov * 0.5f) / Size;

    /// The bars as ONE skinned mesh, every vertex on bone 0: moving the bone moves them all.
    private static SkinnedMesh SkinnedBars()
    {
        SkinnedMesh bars = new SkinnedMesh();
        StaticMesh cube = Primitives.Cube(1.0f);
        uint barIndices = cube.Indices.Count;

        // The buffer appends through its own cursor within the count, so the count comes first.
        bars.Indices.Resize(41 * barIndices);

        // Bone 0, weight one: NOT default, whose zero weights collapse every vertex to the
        // origin.
        VertexSkinning one = VertexSkinning.Create();

        for (int b = -20; b <= 20; b++)
        {
            uint first = (uint)bars.Vertices.Count;
            Float3 at = new Float3(0.3f * b, 0.0f, -WallDistance + 0.01f);
            foreach (StaticMeshVertex vertex in cube.Vertices)
            {
                StaticMeshVertex v = vertex;
                v.Position = new Float3(v.Position.X * 0.1f, v.Position.Y * 20.0f,
                    v.Position.Z * 0.02f) + at;
                bars.Vertices.Add(v);
                bars.Skinning.Add(one);
            }

            for (uint k = 0; k < barIndices; k++)
            {
                bars.Indices.Add(first + cube.Indices.Get(k));
            }
        }

        bars.Bounds = AABB.FromCenterExtents(new Float3(0, 0, -WallDistance),
            new Float3(7.0f, 10.0f, 0.1f));
        bars.SubMeshes.Add(new SubMesh(0, (int)bars.Indices.Count, 0,
            PrimitiveType.Triangles));
        return bars;
    }

    /// Renders Frames with the camera stepping `step` along +X a frame (TAA on or off) and reads
    /// back the last Kept into `kept`. `skinnedStep`: the camera stays and the bars, one skinned
    /// mesh, slide that far along -X a frame by their bone; `twin` adds a copy hidden behind the
    /// wall, so the two batch and draw by the instanced path. `leftHalf`: the view fills only the
    /// target's left half, one side of a split screen, with a projection for that half.
    private static bool RenderSlide(BackendProbeFixture fixture, float step, bool taaOn,
        SideView side, List<CapturedImage> kept, float skinnedStep = 0.0f, bool twin = false,
        bool leftHalf = false)
    {
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return false;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return false;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return false;
        }

        using TaaPass taa = new TaaPass(device, shaders);
        if (taa.Initialize().IsError)
        {
            return false;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap, null,
            null, null, null, taaOn ? taa : null);

        // A dark wall and bright vertical bars just in front of it, 0.3 m apart, 0.1 m wide.
        StaticMesh cube = Primitives.Cube(1.0f);
        Material dark = MaterialPresets.CreatePbr("taa.wall",
            new Float4(0.05f, 0.05f, 0.05f, 1.0f), 0.0f, 0.9f);
        Material bright = MaterialPresets.CreatePbr("taa.bar",
            new Float4(0.9f, 0.9f, 0.9f, 1.0f), 0.0f, 0.9f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        // Each draw is its own entity: the renderer keeps each one's previous world matrix (the
        // motion vectors) by entity id, so draws sharing an id would take each other's.
        ulong nextEntity = 1;

        void AddSlab(Float3 size, Float3 at, Material material)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.EntityId = nextEntity++;
            data.World = Float4x4.Scale(size) * Float4x4.Translation(at);
            data.WorldCenter = at;
            data.WorldRadius = Diligent.Core.Math.Length(size);
            data.Mesh = cube;
            data.Material = material;
            data.Category = RenderCategories.Opaque;
        }

        AddSlab(new Float3(40.0f, 20.0f, 0.1f),
            new Float3(0.0f, 0.0f, -WallDistance - 0.05f), dark);
        for (int b = -20; (b <= 20) && (skinnedStep == 0.0f); b++)
        {
            AddSlab(new Float3(0.1f, 20.0f, 0.02f),
                new Float3(0.3f * b, 0.0f, -WallDistance + 0.01f), bright);
        }

        // This frame's pose and last frame's (the motion vectors), the same palettes every frame
        // with their poses moving. The render data holds each array, so writing its element
        // moves the pose as the Beef's pointer did.
        Float4x4[] palette = [Float4x4.Identity()];
        Float4x4[] previous = [Float4x4.Identity()];

        if (skinnedStep != 0.0f)
        {
            SkinnedMesh bars = SkinnedBars();

            void AddBars(Float4x4 world, Float3 center)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.EntityId = nextEntity++;
                data.World = world;
                data.WorldCenter = center;
                data.WorldRadius = 20.0f;
                data.Mesh = bars;
                data.Material = bright;
                data.Category = RenderCategories.Opaque;

                // Sorted by their batch, not their depth, so the wall between them does not
                // split the twins' run.
                data.SortBatchKey = SortKeys.BatchKey(bars, bright);
                data.BoneMatrices = palette;
                data.PreviousBoneMatrices = previous;
            }

            AddBars(Float4x4.Identity(), new Float3(0.0f, 0.0f, -WallDistance));
            if (twin)
            {
                AddBars(Float4x4.Translation(new Float3(0.0f, 0.0f, -6.0f)),
                    new Float3(0.0f, 0.0f, -6.0f - WallDistance));
            }
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "taa.probe.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return false;
        }

        textureDesc.Label = "taa.probe.side";
        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle sideTarget))
        {
            device.DestroyTexture(ref target);
            return false;
        }

        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            if (!device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle targetView))
            {
                return false;
            }

            if (!device.CreateTextureView(sideTarget, viewDesc).TryGetValue(
                out TextureViewHandle sideTargetView))
            {
                return false;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return false;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return false;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
                HistoryKey = side.Keyed ? 1ul : 0ul,
            };

            settings.Post.BloomEnabled = false;
            settings.Post.TaaEnabled = taaOn;
            settings.Post.NeedsMotion = taaOn;

            if (leftHalf)
            {
                settings.ViewportWidth = Size / 2;
                settings.ViewportHeight = Size;
            }

            ViewSettings sideSettings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = sideTarget,
                TargetFinalState = ResourceState.CopySrc,
                HistoryKey = side.Keyed ? 2ul : 0ul,
            };

            sideSettings.Post.BloomEnabled = false;
            sideSettings.Post.TaaEnabled = false;
            bool sideDrawn = false;

            // Looking down at the wall from above: nothing like the main view.
            ViewCamera sideCamera = new ViewCamera
            {
                Position = new Float3(0.0f, 20.0f, -WallDistance),
            };

            sideCamera.View = Float4x4.LookAtRH(sideCamera.Position,
                new Float3(0.0f, 0.0f, -WallDistance), new Float3(0, 0, -1));
            sideCamera.Projection = Float4x4.PerspectiveFovRH(Fov, 1.0f, 0.1f, 100.0f);

            for (uint i = 0; i < Frames; i++)
            {
                previous[0] = palette[0];
                palette[0] = Float4x4.Translation(new Float3(-skinnedStep * i, 0.0f, 0.0f));
                Float3 eye = new Float3(step * i, 0.0f, 0.0f);

                ViewCamera camera = new ViewCamera
                {
                    Position = eye,
                };

                camera.View = Float4x4.LookAtRH(eye, eye + new Float3(0, 0, -1),
                    new Float3(0, 1, 0));
                camera.Projection = Float4x4.PerspectiveFovRH(Fov, leftHalf ? 0.5f : 1.0f,
                    0.1f, 100.0f);

                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return false;
                }

                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.SetDeltaSeconds(1.0f / 60.0f);
                frame.Begin(encoder!, i % 2);

                if (side.On && (i % 2 == 0))
                {
                    sideSettings.TargetCurrentState = sideDrawn ? ResourceState.CopySrc
                        : ResourceState.Undefined;
                    sideDrawn = true;
                    _ = frame.AddView(scene, sideCamera, sideSettings, sideTargetView,
                        TextureFormat.RGBA8Unorm, Size, Size);
                }

                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);

                if (i + Kept >= Frames)
                {
                    kept.Add(RhiTestSupport.Readback(device, target, Size, Size));
                }
            }

            device.WaitIdle();

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref sideTargetView);
            device.DestroyTextureView(ref targetView);
            return true;
        }
        finally
        {
            device.DestroyTexture(ref sideTarget);
            device.DestroyTexture(ref target);
        }
    }

    /// How far the resolved image strays from moving with the scene: the mean difference between
    /// each frame and the one before shifted `shift` pixels left (the scene's motion), over the
    /// interior columns (those before `xEnd`).
    private static float MeanStray(List<CapturedImage> frames, uint shift, uint xEnd = Size)
    {
        double sum = 0.0;
        uint count = 0;

        for (int f = 1; f < frames.Count; f++)
        {
            for (uint y = 8; y + 8 < Size; y++)
            {
                for (uint x = 8; x + 8 < xEnd; x++)
                {
                    Span<byte> now = frames[f].At(x, y);
                    Span<byte> before = frames[f - 1].At(x + shift, y);
                    for (int c = 0; c < 3; c++)
                    {
                        sum += System.Math.Abs(now[c] - before[c]);
                    }

                    count++;
                }
            }
        }

        return (count > 0) ? (float)(sum / count) : 0.0f;
    }

    /// The stray of one run, or -1 when it did not render.
    private static float Stray(BackendProbeFixture fixture, float step, bool taaOn,
        SideView side, uint shift, float skinnedStep = 0.0f, bool twin = false,
        bool leftHalf = false)
    {
        List<CapturedImage> frames = [];
        if (!RenderSlide(fixture, step, taaOn, side, frames, skinnedStep, twin, leftHalf)
            || (frames.Count != Kept))
        {
            return -1.0f;
        }

        foreach (CapturedImage image in frames)
        {
            if (!image.Valid)
            {
                return -1.0f;
            }
        }

        return MeanStray(frames, shift, leftHalf ? Size / 2 : Size);
    }

    /// A second view drawn on alternate frames BEFORE the main one, into a target of its own
    /// (TAA off, as a render texture's camera). `Keyed` gives both views a history key, as the
    /// render subsystem does; otherwise they are known by their place in the list.
    private readonly struct SideView
    {
        public SideView()
        {
            On = false;
            Keyed = false;
        }

        public SideView(bool on, bool keyed)
        {
            On = on;
            Keyed = keyed;
        }

        public bool On { get; }

        public bool Keyed { get; }
    }
}
