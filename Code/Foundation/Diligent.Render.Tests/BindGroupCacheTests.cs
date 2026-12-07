using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The passes' bind group cache keeps a group only while every view it binds is the same view of
/// the same texture. TAA once checked only its jittered colour: on the player's first frame the
/// motion texture differed from every later frame's while the colour did not, so the group built
/// for one of its two history textures kept frame 0's motion vectors, and every other frame's edges
/// flickered. These replay that sequence on stand-ins; no device.
public sealed class BindGroupCacheTests
{
    /// A view stand-in, never bound: a distinct handle each time, as a device's are.
    private uint m_nextStub;

    /// A bind group stand-in: a distinct handle each time.
    private uint m_nextGroup;

    [Fact]
    public void AGroupIsRebuiltWhenAnyInputChangedNotOnlyTheFirst()
    {
        TextureViewHandle colour = StubView();
        TextureViewHandle motionFirst = StubView();
        TextureViewHandle motion = StubView();
        TextureViewHandle depth = StubView();
        TextureViewHandle historyA = StubView();
        TextureViewHandle historyB = StubView();
        BindGroupHandle group0 = StubGroup();
        BindGroupHandle group1 = StubGroup();
        BindGroupHandle group2 = StubGroup();
        BindGroupCache cache = new BindGroupCache();

        // Frame 0 reads history A: the colour, the first frame's motion, the depth.
        BindGroupInputs frame0 = Inputs(colour, 9, motionFirst, 3, depth, 1);
        Assert.False(cache.Find(historyA, frame0, out BindGroupHandle stale).IsValid);
        Assert.False(stale.IsValid);
        cache.Store(historyA, frame0, group0);

        // Frame 1 reads history B with this frame's motion texture: a group of its own.
        BindGroupInputs steady = Inputs(colour, 9, motion, 2, depth, 1);
        Assert.False(cache.Find(historyB, steady, out stale).IsValid);
        cache.Store(historyB, steady, group1);

        // Frame 2 reads history A again: the same colour and depth, but this frame's motion. The
        // frame 0 group binds the wrong motion vectors, so it is handed back, not returned.
        Assert.False(cache.Find(historyA, steady, out stale).IsValid);
        Assert.Equal(group0, stale);
        Assert.Equal(1, cache.Count);
        cache.Store(historyA, steady, group2);

        // Steady state: both history textures hit with this frame's inputs.
        Assert.Equal(group2, cache.Find(historyA, steady, out stale));
        Assert.False(stale.IsValid);
        Assert.Equal(group1, cache.Find(historyB, steady, out stale));

        // The same view back over another texture (a new generation) is a different input.
        Assert.False(cache.Find(historyB, Inputs(colour, 9, motion, 2, depth, 2), out stale).IsValid);
        Assert.Equal(group1, stale);

        // History A is untouched by B's miss.
        Assert.Equal(group2, cache.Find(historyA, steady, out stale));

        // An input missing: no group can be built.
        BindGroupInputs missing = steady;
        missing.Set(1, TextureViewHandle.Invalid, 0);
        Assert.False(missing.Complete);
        Assert.True(steady.Complete);

        // Teardown hands every held group to the owner: A's (B's was handed back as stale).
        int released = 0;
        cache.Release(_ => released++);
        Assert.Equal(1, released);
        Assert.Equal(0, cache.Count);
    }

    /// A view made in a destroyed one's slot is another handle (its count moved on): a key or an
    /// input that is such a view is a miss, though its slot is the same.
    [Fact]
    public void AViewInADestroyedOnesSlotIsANewView()
    {
        TextureViewHandle colour = StubView();
        TextureViewHandle history = StubView();
        BindGroupHandle group = StubGroup();
        BindGroupCache cache = new BindGroupCache();
        BindGroupInputs inputs = Inputs(colour, 1, colour, 1, colour, 1);
        cache.Store(history, inputs, group);
        Assert.Equal(group, cache.Find(history, inputs, out BindGroupHandle stale));

        // The history key reborn in the same slot.
        TextureViewHandle rebornHistory =
            new TextureViewHandle(history.Index, history.Generation + 1);
        Assert.False(cache.Find(rebornHistory, inputs, out stale).IsValid);

        // An input reborn in the same slot.
        TextureViewHandle rebornColour = new TextureViewHandle(colour.Index, colour.Generation + 1);
        Assert.False(cache
            .Find(history, Inputs(rebornColour, 1, rebornColour, 1, rebornColour, 1), out stale)
            .IsValid);
        Assert.Equal(group, stale);
    }

    /// SSGI's composite also binds a scene's sky lighting buffer: two views of different scenes
    /// share one history texture when they take turns, so the buffer (and its context's generation)
    /// is an input like the views, and a group built with another scene's sky is not handed back.
    [Fact]
    public void TheBoundBufferAndItsGenerationAreInputsToo()
    {
        TextureViewHandle colour = StubView();
        TextureViewHandle history = StubView();

        // Two buffers' handles: plain values, no device needed.
        BufferHandle skyA = new BufferHandle(0, (1 << 24) | 1);
        BufferHandle skyB = new BufferHandle(1, (1 << 24) | 1);
        BindGroupHandle group0 = StubGroup();
        BindGroupHandle group1 = StubGroup();
        BindGroupCache cache = new BindGroupCache();

        BindGroupInputs withA = Inputs(colour, 1, colour, 1, colour, 1);
        withA.SetBuffer(skyA, 7);
        cache.Store(history, withA, group0);
        Assert.Equal(group0, cache.Find(history, withA, out BindGroupHandle stale));

        // Another scene's sky.
        BindGroupInputs withB = withA;
        withB.SetBuffer(skyB, 8);
        Assert.False(cache.Find(history, withB, out stale).IsValid);
        Assert.Equal(group0, stale);

        // The same buffer, rebuilt: a new context generation.
        cache.Store(history, withB, group1);
        BindGroupInputs regenerated = withB;
        regenerated.SetBuffer(skyB, 9);
        Assert.False(cache.Find(history, regenerated, out stale).IsValid);
        Assert.Equal(group1, stale);
    }

    /// A pass keeps one entry per (view, frame in flight). A fixed table shared a slot between view
    /// 0 and view 8, so a ninth view rebuilt the first view's group under it every frame.
    [Fact]
    public void EveryViewAFrameDrawsHasSlotsOfItsOwnHoweverManyViews()
    {
        ViewSlots<int> slots = new ViewSlots<int>();
        slots.SetFramesInFlight(2);
        const uint Views = 20;
        for (uint v = 0; v < Views; v++)
        {
            for (uint f = 0; f < 2; f++)
            {
                slots.At(v, f) = (int)((v * 2) + f + 1);
            }
        }

        Assert.Equal(Views, slots.Views);
        for (uint v = 0; v < Views; v++)
        {
            for (uint f = 0; f < 2; f++)
            {
                Assert.Equal((int)((v * 2) + f + 1), slots.At(v, f));
            }
        }

        // The device's frame index wraps to the frames in flight.
        Assert.Equal(slots.At(3, 0), slots.At(3, 4));
        Assert.Equal((int)(Views * 2), slots.All.Length);
    }

    /// TAA's inputs: jittered colour, motion, depth.
    private static BindGroupInputs Inputs(TextureViewHandle colour, ulong colourGeneration,
        TextureViewHandle motion, ulong motionGeneration, TextureViewHandle depth,
        ulong depthGeneration)
    {
        BindGroupInputs inputs = new BindGroupInputs(3);
        inputs.Set(0, colour, colourGeneration);
        inputs.Set(1, motion, motionGeneration);
        inputs.Set(2, depth, depthGeneration);
        return inputs;
    }

    private TextureViewHandle StubView() => new TextureViewHandle(m_nextStub++, (1 << 24) | 1);

    private BindGroupHandle StubGroup() => new BindGroupHandle(m_nextGroup++, (1 << 24) | 1);
}
