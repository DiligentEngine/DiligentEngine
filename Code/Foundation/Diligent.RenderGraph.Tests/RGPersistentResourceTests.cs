using System;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The persistent resource's slots.
public class RGPersistentResourceTests
{
    /// A single slot resource answers the same texture for both this frame and the last: a single
    /// buffered history reads what it is about to overwrite, which is the caller's business rather
    /// than a reason to answer nothing.
    [Fact]
    public void ASingleSlotAnswersItselfForBoth()
    {
        using NullDevice device = new NullDevice();
        TextureHandle texture = device.MakeTexture(4, 4,
            "RGPersistentResourceTests.ASingleSlotAnswersItselfForBoth");

        PersistentResource resource =
            new PersistentResource(texture, TextureViewHandle.Invalid);
        Assert.False(resource.IsPingPong);
        Assert.Equal(texture, resource.CurrentTexture);
        Assert.Equal(texture, resource.PreviousTexture);

        resource.Swap();
        Assert.Equal(texture, resource.CurrentTexture);
    }

    [Fact]
    public void PingPongAlternatesBetweenItsSlots()
    {
        using NullDevice device = new NullDevice();
        TextureHandle first = device.MakeTexture(4, 4,
            "RGPersistentResourceTests.PingPongAlternatesBetweenItsSlots");
        TextureHandle second = device.MakeTexture(4, 4,
            "RGPersistentResourceTests.PingPongAlternatesBetweenItsSlots");

        PersistentResource resource = new PersistentResource(first, second,
            TextureViewHandle.Invalid, TextureViewHandle.Invalid);
        Assert.True(resource.IsPingPong);
        Assert.Equal(first, resource.CurrentTexture);
        Assert.Equal(second, resource.PreviousTexture);

        resource.Swap();
        Assert.Equal(second, resource.CurrentTexture);
        Assert.Equal(first, resource.PreviousTexture);
    }

    /// The active slot can be RE-POINTED, which is what a resize does after the external texture
    /// is recreated.
    [Fact]
    public void TheActiveSlotCanBeRepointed()
    {
        using NullDevice device = new NullDevice();
        TextureHandle original = device.MakeTexture(4, 4,
            "RGPersistentResourceTests.TheActiveSlotCanBeRepointed");
        TextureHandle resized = device.MakeTexture(8, 8,
            "RGPersistentResourceTests.TheActiveSlotCanBeRepointed");

        PersistentResource resource =
            new PersistentResource(original, TextureViewHandle.Invalid);
        resource.UpdateTexture(resized, TextureViewHandle.Invalid);
        Assert.Equal(resized, resource.CurrentTexture);
    }

    /// The cross frame tracking starts at the FIRST FRAME, which is what tells the solver to take
    /// the texture's own initial state rather than a state from a frame that never ran.
    [Fact]
    public void TheTrackingStartsAtTheFirstFrame()
    {
        PersistentResource resource =
            new PersistentResource(TextureHandle.Invalid, TextureViewHandle.Invalid);
        Assert.True(resource.FirstFrame);
        Assert.Equal(ResourceState.Undefined, resource.LastKnownState);
        Assert.Empty(resource.SubresourceStates);
    }
}
