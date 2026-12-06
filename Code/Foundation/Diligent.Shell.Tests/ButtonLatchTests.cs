using Xunit;

namespace Diligent.Shell.Tests;

/// The latch every shell's keys and buttons keep: a press and its release in one frame read as
/// both, a repeat of the state is no new edge, and a frame's start clears the edges but not the
/// state.
public class ButtonLatchTests
{
    [Fact]
    public void ButtonLatchKeepsTheFramesEdges()
    {
        ButtonLatch latch = default;
        latch.Set(true);
        latch.Set(true); // a repeat
        latch.Set(false);
        latch.Set(true);
        Assert.True(latch.Down && latch.Pressed && latch.Released);

        latch.BeginFrame();
        Assert.True(latch.Down && !latch.Pressed && !latch.Released);
        latch.Set(true);
        Assert.False(latch.Pressed, "held is not pressed again");
    }

    /// A tap whose press and release share a frame reads as pressed and released, and up.
    [Fact]
    public void APressAndReleaseInOneFrameReadAsBoth()
    {
        ButtonLatch latch = default;
        latch.BeginFrame();
        latch.Set(true);
        latch.Set(false);
        Assert.True(!latch.Down && latch.Pressed && latch.Released);
    }
}
