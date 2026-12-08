using Diligent.Core;
using Xunit;

namespace Diligent.Render.Tests;

/// The lights a view shades past its budget: the forward and the cluster build shade the first
/// RenderLimits.MaxLightsPerView, so a scene with more ranks them by what each brings to the view.
public sealed class LightRankingTests
{
    /// With one light past the budget, a bright light beside the camera extracted last was the one
    /// cut.
    [Fact]
    public void PastThePerViewBudgetTheLightsThatMatterToTheViewAreKept()
    {
        using ExtractedScene scene = new ExtractedScene();
        scene.SetViewOrigin(new Float3(0, 0, 0));
        for (uint i = 0; i < RenderLimits.MaxLightsPerView; i++)
        {
            GpuLight dim = new GpuLight
            {
                // Point.
                Type = 1.0f,
                PositionWS = new Float3(500.0f + i, 0, 0),
                Range = 5.0f,
                Intensity = 0.5f,
            };
            scene.AddLight(dim);
        }

        GpuLight sun = new GpuLight
        {
            Type = 0.0f,
            Intensity = 0.1f,
        };
        scene.AddLight(sun);

        GpuLight lamp = new GpuLight
        {
            // Spot, beside the view.
            Type = 2.0f,
            PositionWS = new Float3(1, 2, 0),
            Range = 10.0f,
            Intensity = 20.0f,
            ShadowIndex = 3.0f,
        };
        scene.AddLight(lamp);
        Assert.Equal((int)RenderLimits.MaxLightsPerView + 2, scene.Lights.Length);

        scene.RankLights();
        System.ReadOnlySpan<GpuLight> lights = scene.Lights;
        Assert.Equal((int)RenderLimits.MaxLightsPerView + 2, lights.Length);
        Assert.Equal(0.0f, lights[0].Type);
        Assert.Equal(2.0f, lights[1].Type);
        Assert.Equal(3.0f, lights[1].ShadowIndex);

        // The dim ones keep their extraction order among themselves (the ranking is stable).
        Assert.Equal(500.0f, lights[2].PositionWS.X);
        Assert.Equal(500.0f + (RenderLimits.MaxLightsPerView - 1),
            lights[(int)RenderLimits.MaxLightsPerView + 1].PositionWS.X);
    }

    /// Within the budget every light is shaded, so the order stays the extraction order.
    [Fact]
    public void WithinTheBudgetLightsKeepExtractionOrder()
    {
        using ExtractedScene scene = new ExtractedScene();
        scene.SetViewOrigin(new Float3(0, 0, 0));
        GpuLight far = new GpuLight
        {
            Type = 1.0f,
            PositionWS = new Float3(100, 0, 0),
        };
        GpuLight near = far;
        near.PositionWS = new Float3(1, 0, 0);
        scene.AddLight(far);
        scene.AddLight(near);
        scene.RankLights();
        Assert.Equal(100.0f, scene.Lights[0].PositionWS.X);
    }
}
