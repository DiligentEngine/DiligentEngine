using System;
using Diligent.Core;
using Diligent.Render;
using Xunit;

namespace Imgui.Tests;

/// The geometry the interface draws with as a screen overlay: its window-pixel vertices and clip
/// rectangles taken onto a target the window is drawn into turned (a pre-rotated swapchain).
///
/// NO DEVICE: everything here is arithmetic on the view, which is the half of the renderer that
/// can be checked without a GPU. What a device would add is the upload and the pipeline, and the
/// playground samples are what exercise those.
public class ImguiRendererTests
{
    [Fact]
    public void AnUnturnedWindowSpansTheTargetYDown()
    {
        Float4x4 projection = Projection(800, 400, ContentRotation.None);
        Float2 topLeft = Clip(new Float2(0.0f, 0.0f), projection);
        Float2 bottomRight = Clip(new Float2(800.0f, 400.0f), projection);
        Assert.True(Near(topLeft.X, -1.0f) && Near(topLeft.Y, 1.0f),
            $"the top left landed at {topLeft.X}, {topLeft.Y}");
        Assert.True(Near(bottomRight.X, 1.0f) && Near(bottomRight.Y, -1.0f),
            $"the bottom right landed at {bottomRight.X}, {bottomRight.Y}");
    }

    /// A 400 x 800 window drawn turned into an 800 x 400 target.
    [Fact]
    public void AQuarterTurnTakesTheWindowsTopLeftToTheTargetsTopRight()
    {
        Float4x4 projection = Projection(800, 400, ContentRotation.Quarter);
        Float2 topLeft = Clip(new Float2(0.0f, 0.0f), projection);
        Assert.True(Near(topLeft.X, 1.0f) && Near(topLeft.Y, 1.0f),
            $"the top left landed at {topLeft.X}, {topLeft.Y}");
        Float2 topRight = Clip(new Float2(400.0f, 0.0f), projection);
        Assert.True(Near(topRight.X, 1.0f) && Near(topRight.Y, -1.0f),
            $"the top right landed at {topRight.X}, {topRight.Y}");
        Float2 bottomLeft = Clip(new Float2(0.0f, 800.0f), projection);
        Assert.True(Near(bottomLeft.X, -1.0f) && Near(bottomLeft.Y, 1.0f),
            $"the bottom left landed at {bottomLeft.X}, {bottomLeft.Y}");
    }

    [Fact]
    public void AHalfTurnTakesTheWindowsTopLeftToTheTargetsBottomRight()
    {
        Float2 topLeft = Clip(new Float2(0.0f, 0.0f), Projection(800, 400,
            ContentRotation.Half));
        Assert.True(Near(topLeft.X, 1.0f) && Near(topLeft.Y, -1.0f),
            $"the top left landed at {topLeft.X}, {topLeft.Y}");
    }

    [Fact]
    public void UnturnedAClipRectangleIsKeptInsideTheTarget()
    {
        Assert.True(ImguiRenderer.Scissor(new Rectangle(-10.0f, 20.0f, 100.0f, 500.0f),
            ContentRotation.None, new Float2(800.0f, 400.0f), 800, 400, out uint x, out uint y,
            out uint w, out uint h));
        Assert.Equal(0u, x);
        Assert.Equal(20u, y);
        Assert.Equal(90u, w);
        Assert.Equal(380u, h);
    }

    /// The window's top-left 100 x 50 lands on the target's right edge, 50 wide and 100 tall.
    [Fact]
    public void AQuarterTurnTurnsTheClipRectangleWithTheWindow()
    {
        Assert.True(ImguiRenderer.Scissor(new Rectangle(0.0f, 0.0f, 100.0f, 50.0f),
            ContentRotation.Quarter, new Float2(400.0f, 800.0f), 800, 400, out uint x,
            out uint y, out uint w, out uint h));
        Assert.Equal(750u, x);
        Assert.Equal(0u, y);
        Assert.Equal(50u, w);
        Assert.Equal(100u, h);
    }

    [Fact]
    public void AClipRectangleWhollyOffTheTargetDrawsNothing()
    {
        Assert.False(ImguiRenderer.Scissor(new Rectangle(900.0f, 0.0f, 50.0f, 50.0f),
            ContentRotation.None, new Float2(800.0f, 400.0f), 800, 400, out _, out _, out _,
            out _));
        Assert.False(ImguiRenderer.Scissor(new Rectangle(10.0f, 10.0f, 0.0f, 50.0f),
            ContentRotation.None, new Float2(800.0f, 400.0f), 800, 400, out _, out _, out _,
            out _));
    }

    /// Where a window point lands in clip space under `projection` (row vectors).
    private static Float2 Clip(Float2 point, Float4x4 projection)
    {
        Float4 p = new Float4(point.X, point.Y, 0.0f, 1.0f) * projection;
        return new Float2(p.X / p.W, p.Y / p.W);
    }

    private static Float4x4 Projection(uint width, uint height, ContentRotation turn)
    {
        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = width,
            Height = height,
            PreRotation = turn,
        };

        return ImguiRenderer.Projection(new Float2(width, height),
            view.WindowToTargetTransform);
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-4f;
}
