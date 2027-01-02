namespace Diligent.Sprites.Tests;

using System.Collections.Generic;
using Diligent.Core;
using Xunit;

/// The clip clock, its events, the frames a prefix names and the quad a frame draws as.
public class SpriteClipTests
{
    private static SpriteClip Walk(bool loop) => new SpriteClip
    {
        Name = "walk",
        Frames = ["w0", "w1", "w2", "w3"],
        SecondsPerFrame = 0.25f,
        Loop = loop,
        Events = [new SpriteClipEvent(0, "start"), new SpriteClipEvent(2, "step")],
    };

    [Fact]
    public void ALoopingClipGoesRoundAndAOnceClipHoldsItsLastFrameAndEnds()
    {
        SpriteClip loop = Walk(true);
        Assert.Equal(0, SpriteClipClock.FrameAt(loop, 0.0f, out bool ended));
        Assert.False(ended);
        Assert.Equal(2, SpriteClipClock.FrameAt(loop, 0.6f, out _));
        Assert.Equal(1, SpriteClipClock.FrameAt(loop, 1.3f, out ended));
        Assert.False(ended);

        SpriteClip once = Walk(false);
        Assert.Equal(3, SpriteClipClock.FrameAt(once, 0.9f, out ended));
        Assert.False(ended);
        Assert.Equal(3, SpriteClipClock.FrameAt(once, 1.0f, out ended));
        Assert.True(ended);
        Assert.Equal(3, SpriteClipClock.FrameAt(once, 5.0f, out ended));
        Assert.True(ended);

        Assert.Equal(-1, SpriteClipClock.FrameAt(new SpriteClip(), 1.0f, out _));
    }

    [Fact]
    public void AStretchOfPlayRaisesTheEventsOfTheFramesItBringsOnEachPass()
    {
        List<SpriteClipEvent> events = [];
        SpriteClip loop = Walk(true);
        SpriteClipClock.EventsBetween(loop, 0.0f, 0.1f, events);
        Assert.Equal(["start"], events.ConvertAll(e => e.Name));

        events.Clear();
        SpriteClipClock.EventsBetween(loop, 0.1f, 0.5f, events);
        Assert.Empty(events); // frame two comes on at 0.5, which the next stretch has

        SpriteClipClock.EventsBetween(loop, 0.5f, 2.2f, events);
        Assert.Equal(["step", "start", "step", "start"], events.ConvertAll(e => e.Name));

        events.Clear();
        SpriteClipClock.EventsBetween(Walk(false), 0.4f, 9.0f, events);
        Assert.Equal(["step"], events.ConvertAll(e => e.Name));
    }

    [Fact]
    public void APrefixNamesItsFramesInTheOrderOfTheirNumbers()
    {
        List<string> frames = [];
        SpriteClip.FramesWithPrefix(
            ["run_10.png", "run_2.png", "idle_0.png", "run_1.png", "run_extra.png"], "run_",
            frames);
        Assert.Equal(["run_extra.png", "run_1.png", "run_2.png", "run_10.png"], frames);
    }

    [Fact]
    public void ATrimmedFrameDrawsWhereItLayInItsPictureFromThePivot()
    {
        // A 32 by 48 picture trimmed to 20 by 30, its kept part 1 right and 4 down of centre.
        SpriteFrame frame = new SpriteFrame("a", 36, 2, 20, 30)
        {
            Offset = new Float2(1.0f, -4.0f),
            SourceWidth = 32,
            SourceHeight = 48,
        };
        SpriteFrameQuad quad = SpriteFrameQuad.Of(frame, 128, 64, 16.0f, new Float2(0.5f, 0.0f),
            new Float2(1.0f, 1.0f));
        Assert.Equal(new Float2(20.0f / 16.0f, 30.0f / 16.0f), quad.Size);

        // From the bottom centre: across by the offset, up by half the picture less four.
        Assert.Equal(new Float2(1.0f / 16.0f, 20.0f / 16.0f), quad.Offset);
        Assert.Equal(new Float4(36.0f / 128.0f, 2.0f / 64.0f, 20.0f / 128.0f, 30.0f / 64.0f),
            quad.UvRect);

        // A turned frame covers height by width on the sheet.
        frame.Rotated = true;
        quad = SpriteFrameQuad.Of(frame, 128, 64, 16.0f, new Float2(0.5f, 0.5f),
            new Float2(2.0f, 2.0f));
        Assert.True(quad.Rotated);
        Assert.Equal(new Float4(36.0f / 128.0f, 2.0f / 64.0f, 30.0f / 128.0f, 20.0f / 64.0f),
            quad.UvRect);
        Assert.Equal(new Float2(40.0f / 16.0f, 60.0f / 16.0f), quad.Size);
        Assert.Equal(new Float2(2.0f / 16.0f, -8.0f / 16.0f), quad.Offset);

        Assert.Equal(new Float2(0.0f, 1.5f),
            SpriteFrameQuad.PivotOffset(new Float2(2.0f, 3.0f), new Float2(0.5f, 0.0f)));
    }
}
