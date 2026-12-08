using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The shader grid on a real device: a metre grid on the XY plane seen from 5 m draws its lines
/// on world metres, dark between them, and the line through the origin along Y in Y's green.
public sealed class DebugGridProbeTests
{
    private const uint Size = 64;

    [Fact]
    public void TheShaderGridDrawsItsLinesOnWorldMetresDarkBetween()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        RendererRegistry registry = new RendererRegistry();

        using TonemapPass tonemap = new TonemapPass(device, fixture.Shaders!, 2);
        Assert.False(tonemap.Initialize().IsError);

        using DebugDrawPass debugPass = new DebugDrawPass(device, fixture.Shaders!, 2);
        Assert.False(debugPass.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        // A metre grid on the XY plane (U is X, V is Y), the camera on +Z looking at the
        // origin.
        DebugDraw global = new DebugDraw();
        GridPlaneDesc grid = new GridPlaneDesc
        {
            Origin = new Float3(0, 0, 0),
            Extent = 50.0f,
            AxisU = new Float3(1, 0, 0),
            AxisV = new Float3(0, 1, 0),
            Spacing = 1.0f,
            Blend = 0.0f,
            CameraPosition = new Float3(0, 0, 5),
            FadeDistance = 200.0f,
        };

        global.DrawGridPlane(grid);
        frame.SetDebug(debugPass, global, null);

        using ExtractedScene scene = new ExtractedScene();
        CapturedImage image = RenderProbe(device, frame, scene);
        Assert.True(image.Valid);

        // A metre is this many pixels at 5 m with a 60 degree view across 64 pixels.
        float pixelsPerMetre = Size / (2.0f * 5.0f * MathF.Tan(0.5f * 1.0472f));

        int ColumnOf(float x) => (int)((0.5f * Size) + (x * pixelsPerMetre));

        uint Brightest(int column, uint rowIndex)
        {
            uint best = 0;
            for (int c = column - 1; c <= column + 1; c++)
            {
                Span<byte> p = image.At((uint)c, rowIndex);
                best = System.Math.Max(best, (uint)(p[0] + p[1] + p[2]));
            }

            return best;
        }

        // A row half a metre above the origin, between the lines along X.
        uint row = (uint)((0.5f * Size) - (0.5f * pixelsPerMetre));
        uint onLine = Brightest(ColumnOf(1.0f), row);
        Span<byte> between = image.At((uint)ColumnOf(0.5f), row);
        uint betweenSum = (uint)(between[0] + between[1] + between[2]);
        string report = $"on the x = 1 line {onLine}, half way to it {betweenSum}";
        Assert.True(onLine > 60, report);
        Assert.True(betweenSum < 20, report);

        // The line through the origin along Y (x = 0) is Y's green.
        uint bestColumn = (uint)ColumnOf(0.0f);
        for (int c = ColumnOf(0.0f) - 1; c <= ColumnOf(0.0f) + 1; c++)
        {
            if (image.At((uint)c, row)[1] > image.At(bestColumn, row)[1])
            {
                bestColumn = (uint)c;
            }
        }

        Span<byte> axis = image.At(bestColumn, row);
        string axisReport = $"the Y axis line {axis[0]}, {axis[1]}, {axis[2]}";
        Assert.True(axis[1] > axis[0] + 40, axisReport);
        Assert.True(axis[1] > axis[2] + 40, axisReport);
    }

    /// Renders `scene` from 5 m up +Z, looking at the origin, into a fresh sRGB target and
    /// reads it back.
    private static CapturedImage RenderProbe(IDevice device, RenderFrame frame,
        ExtractedScene scene)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 5), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 5),
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "probe.target",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));

        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8UnormSrgb,
            };

            Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle targetView));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = new ClearColor
                {
                    R = 0.0f,
                    G = 0.0f,
                    B = 0.0f,
                    A = 1.0f,
                },
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;

            for (uint i = 0; i < 2; i++)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8UnormSrgb, Size, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            device.WaitIdle();

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);
            return image;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
