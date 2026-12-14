using Diligent.Core;
using Diligent.Render;
using Xunit;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.GUI.Tests;

/// The GUI's arithmetic in the world on its own, with no context, no scene and no device: where a
/// billboard shows, where a ray crosses a panel, a pointer's ray and a panel's texture size.
public sealed class GuiWorldMathTests
{
    [Fact]
    public void ABillboardHangsFromItsEntitysProjectedPointLiftedHiddenBehindAndScaledWithDistance()
    {
        GuiBillboardComponent billboard = new GuiBillboardComponent();
        Float4x4 projection = SimpleProjection();
        Float2 viewport = new Float2(200.0f, 100.0f);
        Float3 eye = new Float3(0.0f, 0.0f, 0.0f);

        GuiBillboardPlacement placed = GuiWorldMath.PlaceBillboard(billboard,
            At(new Float3(0.0f, 0.0f, 1.0f)), projection, eye, viewport);
        Assert.True(placed.Shown);
        Assert.True(Near(placed.Anchor.X, 100.0f), "the view's centre");
        Assert.True(Near(placed.Anchor.Y, 50.0f));
        Assert.True(Near(placed.Scale, 1.0f));

        // Lifted half the view's height at that distance.
        billboard.Offset = new Float3(0.0f, 0.5f, 0.0f);
        placed = GuiWorldMath.PlaceBillboard(billboard, At(new Float3(0.0f, 0.0f, 1.0f)),
            projection, eye, viewport);
        Assert.True(Near(placed.Anchor.Y, 25.0f));

        // Screen orientation: the offset turns with the entity (a half turn about z flips the
        // lift).
        billboard.Orientation = GuiBillboardOrientation.Screen;
        Float4x4 turned = At(new Float3(0.0f, 0.0f, 1.0f));
        turned[0, 0] = -1.0f;
        turned[1, 1] = -1.0f;
        placed = GuiWorldMath.PlaceBillboard(billboard, turned, projection, eye, viewport);
        Assert.True(Near(placed.Anchor.Y, 75.0f));

        Assert.False(GuiWorldMath.PlaceBillboard(billboard, At(new Float3(0.0f, 0.0f, -1.0f)),
            projection, eye, viewport).Shown);

        billboard.Offset = new Float3(0.0f, 0.0f, 0.0f);
        billboard.ScaleMode = GuiBillboardScale.Distance;
        billboard.ReferenceDistance = 10.0f;
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard,
            At(new Float3(0.0f, 0.0f, 20.0f)), projection, eye, viewport).Scale, 0.5f));
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard,
            At(new Float3(0.0f, 0.0f, 1.0f)), projection, eye, viewport).Scale, 2.0f),
            "at most MaxScale");
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard,
            At(new Float3(0.0f, 0.0f, 100.0f)), projection, eye, viewport).Scale, 0.3f),
            "at least MinScale");
    }

    /// At a reference resolution a billboard keeps its share of the view at any resolution, fitted
    /// as a canvas is; at constant pixels it keeps its pixels.
    [Fact]
    public void ABillboardAtAReferenceResolutionKeepsItsShareOfTheViewAtAnyResolution()
    {
        GuiBillboardComponent billboard = new GuiBillboardComponent();
        Float4x4 projection = SimpleProjection();
        Float4x4 entity = At(new Float3(0.0f, 0.0f, 1.0f));
        Float3 eye = new Float3(0.0f, 0.0f, 0.0f);

        // ConstantPixel, the default: the same pixels at any resolution.
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard, entity, projection, eye,
            new Float2(3840.0f, 2160.0f)).Scale, 1.0f));

        billboard.ScalerMode = GuiScalerMode.ReferenceResolution;
        billboard.ReferenceResolution = new Float2(1920.0f, 1080.0f);
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard, entity, projection, eye,
            new Float2(1920.0f, 1080.0f)).Scale, 1.0f));
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard, entity, projection, eye,
            new Float2(3840.0f, 2160.0f)).Scale, 2.0f));
        // Fitted by the smaller ratio: 1280 x 800 is 2/3 across and 0.74 down.
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard, entity, projection, eye,
            new Float2(1280.0f, 800.0f)).Scale, 1280.0f / 1920.0f));
        // A view with no size leaves the scale alone.
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard, entity, projection, eye,
            new Float2(0.0f, 0.0f)).Scale, 1.0f));

        // With distance scaling the two multiply: half the size at twice the reference distance,
        // in a view twice the reference.
        billboard.ScaleMode = GuiBillboardScale.Distance;
        billboard.ReferenceDistance = 10.0f;
        Assert.True(Near(GuiWorldMath.PlaceBillboard(billboard,
            At(new Float3(0.0f, 0.0f, 20.0f)), projection, eye,
            new Float2(3840.0f, 2160.0f)).Scale, 1.0f));
    }

    [Fact]
    public void ARayCrossesAWorldPanelWhereItShouldFromEitherFaceAndMissesPastItsEdges()
    {
        // In the xy plane, 2 by 1.
        Float4x4 panel = At(new Float3(0.0f, 0.0f, 0.0f));
        Float2 size = new Float2(2.0f, 1.0f);
        GuiPanelHit hit = GuiWorldMath.RayHitGuiPanel(new Float3(0.0f, 0.0f, 5.0f),
            new Float3(0.0f, 0.0f, -1.0f), panel, size);
        Assert.True(hit.Hit);
        Assert.True(Near(hit.Distance, 5.0f));
        Assert.True(Near(hit.Uv.X, 0.5f));
        Assert.True(Near(hit.Uv.Y, 0.5f));

        // From behind.
        hit = GuiWorldMath.RayHitGuiPanel(new Float3(0.5f, 0.25f, -5.0f),
            new Float3(0.0f, 0.0f, 1.0f), panel, size);
        Assert.True(hit.Hit);
        Assert.True(Near(hit.Uv.X, 0.75f));
        Assert.True(Near(hit.Uv.Y, 0.25f), "v down");

        Assert.True(!GuiWorldMath.RayHitGuiPanel(new Float3(1.5f, 0.0f, 5.0f),
            new Float3(0.0f, 0.0f, -1.0f), panel, size).Hit, "past the edge");
        Assert.True(!GuiWorldMath.RayHitGuiPanel(new Float3(0.0f, 0.0f, 5.0f),
            new Float3(1.0f, 0.0f, 0.0f), panel, size).Hit, "along the plane");
        Assert.True(!GuiWorldMath.RayHitGuiPanel(new Float3(0.0f, 0.0f, 5.0f),
            new Float3(0.0f, 0.0f, 1.0f), panel, size).Hit, "away from it");
    }

    [Fact]
    public void APointersRayLeavesTheNearPlaneAndAPanelsTextureIsItsSizeAtItsDensityWithinLimits()
    {
        // The view's centre looks straight down an identity view's axis.
        ViewCamera camera = new ViewCamera
        {
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 16.0f / 9.0f, 0.1f, 100.0f),
        };
        GuiWorldMath.GuiPointerRay(camera, new Float2(640.0f, 360.0f),
            new Float2(1280.0f, 720.0f), out Float3 origin, out Float3 direction);
        Assert.True(direction.Z < -0.99f, "an identity view looks down -Z");
        Assert.True(Math.Abs(direction.X) < 0.01f);
        Assert.True(Math.Abs(direction.Y) < 0.01f);
        Assert.True(Near(origin.Z, -0.1f), "from the near plane");

        GuiWorldPanelComponent panel = new GuiWorldPanelComponent();
        Assert.True(GuiWorldMath.WorldPanelPixels(panel) == new Float2(320.0f, 180.0f),
            "1.6 by 0.9 at 200");
        panel.SizeMeters = new Float2(0.01f, 100.0f);
        Assert.True(GuiWorldMath.WorldPanelPixels(panel) == new Float2(16.0f, 2044.0f),
            "within 16 and 2044");
        panel.SizeMeters = new Float2(1.0f, 1.0f);
        panel.PixelsPerMeter = 0.0f;
        Assert.True(GuiWorldMath.WorldPanelPixels(panel) == new Float2(16.0f, 16.0f),
            "a density of at least one");
    }

    private static bool Near(float actual, float expected, float tolerance = 0.001f) =>
        Math.Abs(actual - expected) < tolerance;

    /// A projection a test reads at a glance: clip = (x, y, z, z), so a point's place on screen is
    /// (x / z, y / z) and it is behind the camera when z &lt;= 0.
    private static Float4x4 SimpleProjection()
    {
        Float4x4 m = Float4x4.Identity();
        m[2, 3] = 1.0f;
        m[3, 3] = 0.0f;
        return m;
    }

    private static Float4x4 At(Float3 position)
    {
        Float4x4 m = Float4x4.Identity();
        m[3, 0] = position.X;
        m[3, 1] = position.Y;
        m[3, 2] = position.Z;
        return m;
    }
}
