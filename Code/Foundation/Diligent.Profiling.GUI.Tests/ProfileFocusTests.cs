using Diligent.Profiling.Tests;
using Xunit;

namespace Diligent.Profiling.GUI.Tests;

/// The focus every view on a page reads: the frames, the name and the span chosen, each change told
/// to the views; a new source letting the choices go; a name's time in a frame (a recursive scope
/// counted once), the longest and the median frame.
public class ProfileFocusTests
{
    [Fact]
    public void TheFramesTheNameAndTheSpanChosenEachChangeToldOnce()
    {
        KnownSource source = new KnownSource();
        _ = source.AddFrame(10);
        _ = source.AddFrame(20);
        ProfileFocus focus = new ProfileFocus();
        Counting views = new Counting();
        focus.Join(views);
        focus.SetSource(source);
        Assert.Equal(1, views.Sources);
        Assert.True(focus.Frames.Empty);

        focus.SetFrame(1);

        // The source's, then the choice.
        Assert.Equal(2, views.Frames);
        Assert.Equal(1u, focus.Frames.First);

        // The same: nothing told.
        focus.SetFrame(1);
        Assert.Equal(2, views.Frames);

        focus.ChooseName(4, false);
        Assert.True(focus.Name.Is(4, false));
        Assert.False(focus.Name.Is(4, true));
        focus.SetSpan(1030, 1010);
        Assert.Equal(1010, focus.Span.BeginTick);
        Assert.Equal(1030, focus.Span.EndTick);

        // The source's, the name, the span.
        Assert.Equal(3, views.Choices);

        // Other frames: the span went with them, the name stays.
        focus.SetFrame(0);
        Assert.False(focus.Span.Any);
        Assert.True(focus.Name.Any);
        Assert.Equal(4, views.Choices);

        // Another source: every choice goes.
        KnownSource other = new KnownSource();
        focus.SetSource(other);
        Assert.True(focus.Frames.Empty);
        Assert.False(focus.Name.Any);
        focus.Leave(views);
        Assert.Equal(0, focus.ClientCount);
    }

    [Fact]
    public void ANamesTimeInAFrameItsPassesApartARecursiveScopeCountedOnce()
    {
        KnownSource source = new KnownSource();
        uint walk = source.Name("Walk");
        uint other = source.Name("Other");
        FrameRecord frame = source.AddFrame(20);

        // Walk inside Walk (ended first, so listed first), then the outer Walk, then a second one.
        KnownSource.AddScope(frame, walk, 1, 2, 4);
        KnownSource.AddScope(frame, walk, 0, 1, 6);
        KnownSource.AddScope(frame, other, 0, 6, 8);
        KnownSource.AddScope(frame, walk, 0, 8, 11);
        KnownSource.AddPass(frame, walk, 0, 7);

        // 5 + 3, the inner one inside.
        Assert.Equal(
            8, ProfileFrames.NameTicksInFrame(frame, new ChosenName(walk, false)));
        Assert.Equal(
            7, ProfileFrames.NameTicksInFrame(frame, new ChosenName(walk, true)));
        Assert.Equal(0, ProfileFrames.NameTicksInFrame(frame, default));
    }

    [Fact]
    public void TheLongestAndTheMedianFrameOfARange()
    {
        KnownSource source = new KnownSource();
        long[] times = [10, 40, 20, 30, 15];
        foreach (long ms in times)
        {
            _ = source.AddFrame(ms);
        }

        FrameRange all = ProfileFrames.AllFrames(source);
        Assert.Equal(0u, all.First);
        Assert.Equal(4u, all.Last);
        Assert.Equal(1u, ProfileFrames.LongestFrame(source, all).First);

        // 10 15 [20] 30 40.
        Assert.Equal(2u, ProfileFrames.MedianFrame(source, all).First);
        FrameRange some = new FrameRange
        {
            First = 2,
            Last = 3,
            Empty = false,
        };

        // Of two, the shorter.
        Assert.Equal(2u, ProfileFrames.MedianFrame(source, some).First);
        Assert.True(ProfileFrames.LongestFrame(source, new FrameRange()).Empty);
        Assert.True(ProfileFrames.AllFrames(null).Empty);
    }

    private sealed class Counting : IProfileFocusClient
    {
        public int Sources { get; private set; }

        public int Frames { get; private set; }

        public int Choices { get; private set; }

        public void OnProfileSourceChanged() => Sources++;

        public void OnProfileFramesChanged() => Frames++;

        public void OnProfileChoiceChanged() => Choices++;
    }
}
