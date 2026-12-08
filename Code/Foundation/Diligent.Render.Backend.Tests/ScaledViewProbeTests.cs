using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// A view drawn at a scene size of its own and scaled into a rectangle of a target of another
/// shape: a fixed render resolution letterboxed into a wider window. The whole chain runs at the
/// scene size and one present pass scales the image into the rectangle, clearing the rest of the
/// target black.
///
/// The orientation probe's scene (a bright cube above, a dim plane below) at 32 x 32, into the
/// middle 64 x 64 of a 128 x 64 target, on each real backend (the web player presents through
/// WebGPU): the bars stay black, the rectangle holds the scene, and the present keeps it
/// upright; turned three quarters (a landscape game on a portrait screen), the scene's top lands
/// on the rectangle's left.
public sealed class ScaledViewProbeTests
{
    private const uint TargetWidth = 128;

    private const uint TargetHeight = 64;

    private const uint Scene = 32;

    /// The letterbox: the square scene fits the target's height, centred.
    private const int RectX = 32;

    private const uint RectSize = 64;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AScaledViewFillsItsRectangleUprightOrTurnedAndLeavesTheBarsBlack(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        Assert.False(tonemap.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        StaticMesh cubeMesh = Primitives.Cube(1.6f);
        StaticMesh planeMesh = Primitives.Plane(24.0f, 24.0f);
        Material cubeMaterial = MaterialPresets.CreatePbr("probe.cube",
            new Float4(1, 1, 1, 1), 0.0f, 0.6f);

        // 18% grey (linear 0.18), written as the sRGB colour it is entered as.
        Material planeMaterial = MaterialPresets.CreatePbr("probe.plane",
            new Float4(0.461f, 0.461f, 0.461f, 1), 0.0f, 0.8f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        MeshRenderData cube = scene.Add<MeshRenderData>();
        cube.World = Float4x4.Translation(new Float3(0.0f, 2.2f, 0.0f));
        cube.WorldCenter = new Float3(0.0f, 2.2f, 0.0f);
        cube.Mesh = cubeMesh;
        cube.Material = cubeMaterial;
        cube.Category = RenderCategories.Opaque;

        MeshRenderData plane = scene.Add<MeshRenderData>();
        plane.World = Float4x4.Translation(new Float3(0.0f, -1.0f, 0.0f));
        plane.WorldCenter = new Float3(0.0f, -1.0f, 0.0f);
        plane.Mesh = planeMesh;
        plane.Material = planeMaterial;
        plane.Category = RenderCategories.Opaque;

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0.5f, 7), new Float3(0, 0.5f, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0.5f, 7),
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TargetWidth,
            Height = TargetHeight,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "scaled.target",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));
        Assert.True(device.CreateTextureView(target, new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        }).TryGetValue(out TextureViewHandle targetView));
        Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
            out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        IQueue queue = device.GetQueue(QueueType.Graphics, 0);

        // Upright, then turned as a landscape game is on a portrait screen: the same square
        // scene and rectangle, so only the present's turn differs.
        //
        // The fence's value only rises.
        ulong submitted = 0;

        foreach (ContentRotation turn in new[]
            { ContentRotation.None, ContentRotation.ThreeQuarter })
        {
            // The scene's clear is BLUE, so the bars being black is the present's clear, not
            // the scene's leaking out of its rectangle.
            ViewSettings settings = new ViewSettings
            {
                Clear = new ClearColor
                {
                    R = 0.0f,
                    G = 0.0f,
                    B = 1.0f,
                    A = 1.0f,
                },
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
                ViewportX = RectX,
                ViewportY = 0,
                ViewportWidth = RectSize,
                ViewportHeight = RectSize,
                Scene = new SceneSize(Scene, Scene),
            };

            settings.Post.BloomEnabled = false;
            settings.Scene.Rotation = turn;

            for (uint i = 0; i < 2; i++)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                settings.TargetCurrentState = (submitted == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, TargetWidth, TargetHeight);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                submitted++;
                queue.Submit(buffers, fence!, submitted);
                _ = fence!.Wait(submitted, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, TargetWidth,
                TargetHeight);
            Assert.True(image.Valid);

            double bars = 0.0;
            double top = 0.0;
            double bottom = 0.0;
            double left = 0.0;
            double right = 0.0;
            double blue = 0.0;

            for (uint y = 0; y < TargetHeight; y++)
            {
                for (uint x = 0; x < TargetWidth; x++)
                {
                    Span<byte> p = image.At(x, y);
                    bool inside = ((int)x >= RectX) && (x < (uint)RectX + RectSize);

                    // The objects by red and green alone, which the blue clear behind them has
                    // none of.
                    double objects = p[0] + p[1];
                    if (!inside)
                    {
                        bars += objects + p[2];
                        continue;
                    }

                    if (y < TargetHeight / 2)
                    {
                        top += objects;
                    }
                    else
                    {
                        bottom += objects;
                    }

                    if ((int)x < RectX + (int)(RectSize / 2))
                    {
                        left += objects;
                    }
                    else
                    {
                        right += objects;
                    }

                    blue += p[2];
                }
            }

            string at = $"{kind} {turn}: top {top}, bottom {bottom}, left {left}, "
                + $"right {right}";
            Assert.True(bars == 0.0, $"{at}: the bars are black ({bars})");
            Assert.True(blue > 0.0,
                $"{at}: the scene's own clear fills the rectangle behind it");

            if (turn == ContentRotation.None)
            {
                Assert.True(top > 20000.0,
                    $"{at}: the cube lights the rectangle's top half");
                Assert.True(bottom > top * 1.3,
                    $"{at}: and the plane dominates below it: upright");
            }
            else
            {
                // Turned three quarters (the game's top on the screen's left): the cube on the
                // rectangle's left half, the plane on its right.
                Assert.True(left > 20000.0,
                    $"{at}: the cube lights the rectangle's left half");
                Assert.True(right > left * 1.3,
                    $"{at}: and the plane dominates its right: turned");
            }
        }

        device.WaitIdle();

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref targetView);
        device.DestroyTexture(ref target);
    }
}
