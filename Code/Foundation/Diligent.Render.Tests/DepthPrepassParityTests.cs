using Diligent.Core;
using Diligent.RHI;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// What the driver hands a renderer for the depth prepass, which has to agree with what it
/// hands the same renderer for the colour pass.
public sealed class DepthPrepassParityTests
{
    private static bool SameMatrix(Float4x4 a, Float4x4 b)
    {
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                if (Abs(a.M[row][col] - b.M[row][col]) > 0.0001f)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// BOTH passes see the REAL camera view, and the same one.
    ///
    /// That is the invariant behind the level of detail agreeing between them: the selection
    /// reads the view matrix, so a prepass given the identity would place the camera at the
    /// origin, select the finest level everywhere, and write a depth the colour pass then
    /// fights with, dropping far fragments in bands.
    [Fact]
    public void BothPassesSeeTheSameCameraView()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        if (!fixture.Ready)
        {
            return;
        }

        CapturingRenderer capture = new CapturingRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(capture);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Category = RenderCategories.Opaque;
        data.RendererId = capture.RendererId;
        data.WorldRadius = 1.0f;

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(10, 20, 30), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 1000.0f),
            Position = new Float3(10, 20, 30),
            FarZ = 1000.0f,
        };

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 256, 256);
        frame.End();

        Assert.True(capture.SawColorPass);
        Assert.True(capture.SawDepthPass);

        Assert.False(SameMatrix(capture.DepthViewMatrix, Float4x4.Identity()));
        Assert.True(SameMatrix(capture.DepthViewMatrix, camera.View));
        Assert.True(SameMatrix(capture.ColorViewMatrix, camera.View));
    }

    /// The prepass FILLS the instance cache and the colour pass reuses it, which is what
    /// builds each group's instance data once rather than twice.
    [Fact]
    public void ThePrepassFillsTheCacheTheForwardReuses()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        CapturingRenderer capture = new CapturingRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(capture);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Category = RenderCategories.Opaque;
        data.RendererId = capture.RendererId;
        data.WorldRadius = 1.0f;

        ViewCamera camera = RenderFrameFixture.LookingAtTheOrigin();

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.True(capture.DepthFilledInstanceCache);

        // Turned off, the forward fills its own instead, which is the comparison path.
        frame.SetInstanceSharing(false);
        capture.DepthFilledInstanceCache = false;

        frame.Begin(fixture.Encoder, 1);
        _ = frame.AddView(scene, camera, new ViewSettings(), fixture.ColorView,
            TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();
        Assert.False(capture.DepthFilledInstanceCache);
    }

    /// The opaque pass records at the VIEW'S OWN sample count, so its pipelines and its bundle
    /// match the attachments it is recorded into.
    [Fact]
    public void TheOpaquePassRecordsAtTheViewsSampleCount()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(128, 128);
        if (!fixture.Ready)
        {
            return;
        }

        CapturingRenderer capture = new CapturingRenderer();
        RendererRegistry registry = new RendererRegistry();
        registry.Register(capture);

        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);

        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Identity();
        data.Category = RenderCategories.Opaque;
        data.RendererId = capture.RendererId;
        data.WorldRadius = 1.0f;

        frame.Begin(fixture.Encoder, 0);
        _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(), new ViewSettings(),
            fixture.ColorView, TextureFormat.BGRA8Unorm, 128, 128);
        frame.End();

        // Multisampling engages only on the tone mapped path, and there is none here, so the
        // whole chain stays single sampled.
        Assert.Equal(1, capture.ColorSampleCount);
    }
}
