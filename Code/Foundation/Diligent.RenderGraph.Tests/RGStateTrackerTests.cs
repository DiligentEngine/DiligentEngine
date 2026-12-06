using System.Collections.Generic;
using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The subresource state tracker: the uniform fast path, divergence, and the collapse back.
public class RGStateTrackerTests
{
    [Fact]
    public void ItStartsUniform()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(4, 2, ResourceState.Undefined);

        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.Undefined, tracker.UniformState);
        Assert.Equal(ResourceState.Undefined, tracker.GetState(3, 1));
        Assert.Equal(4u, tracker.MipCount);
        Assert.Equal(2u, tracker.LayerCount);
    }

    /// A geometry of nothing is clamped to one, so every index still answers.
    [Fact]
    public void AZeroGeometryIsClampedToOne()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(0, 0, ResourceState.ShaderRead);
        Assert.Equal(1u, tracker.MipCount);
        Assert.Equal(1u, tracker.LayerCount);
        Assert.Equal(ResourceState.ShaderRead, tracker.GetState(0, 0));
    }

    /// Writing the WHOLE resource stays uniform, whatever it was before.
    [Fact]
    public void AWholeResourceWriteStaysUniform()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(4, 2, ResourceState.Undefined);

        tracker.SetState(RGSubresourceRange.All, ResourceState.RenderTarget);
        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.RenderTarget, tracker.UniformState);
    }

    /// Writing PART of it materialises the per subresource storage.
    [Fact]
    public void APartialWriteDiverges()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 4, ResourceState.Undefined);

        tracker.SetState(new RGSubresourceRange(0, 1, 1, 1), ResourceState.DepthStencilWrite);
        Assert.False(tracker.IsUniform);
        Assert.Equal(ResourceState.DepthStencilWrite, tracker.GetState(0, 1));
        Assert.Equal(ResourceState.Undefined, tracker.GetState(0, 0));
        Assert.Equal(ResourceState.Undefined, tracker.GetState(0, 3));
    }

    /// A partial write of the state everything ALREADY HAS diverges nothing: there would be
    /// nothing to remember.
    [Fact]
    public void APartialWriteOfTheSameStateStaysUniform()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 4, ResourceState.ShaderRead);

        tracker.SetState(new RGSubresourceRange(0, 1, 1, 1), ResourceState.ShaderRead);
        Assert.True(tracker.IsUniform);
    }

    /// Once every subresource agrees again it COLLAPSES back, so the divergence costs only as long
    /// as it lasts.
    [Fact]
    public void ItCollapsesWhenTheyAgreeAgain()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 2, ResourceState.Undefined);

        tracker.SetState(new RGSubresourceRange(0, 1, 0, 1), ResourceState.RenderTarget);
        Assert.False(tracker.IsUniform);

        tracker.SetState(new RGSubresourceRange(0, 1, 1, 1), ResourceState.RenderTarget);
        Assert.True(tracker.IsUniform, "both layers agree now");
        Assert.Equal(ResourceState.RenderTarget, tracker.UniformState);
    }

    [Fact]
    public void SettingEverythingCollapsesImmediately()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(2, 2, ResourceState.Undefined);
        tracker.SetState(new RGSubresourceRange(0, 1, 0, 1), ResourceState.RenderTarget);

        tracker.SetAll(ResourceState.Present);
        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.Present, tracker.GetState(1, 1));
    }

    /// A count of zero means the REST from the base, which is what a default range relies on.
    [Fact]
    public void AZeroCountMeansTheRest()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(4, 1, ResourceState.Undefined);

        tracker.SetState(2, 0, 0, 0, ResourceState.ShaderRead);
        Assert.Equal(ResourceState.ShaderRead, tracker.GetState(2, 0));
        Assert.Equal(ResourceState.ShaderRead, tracker.GetState(3, 0));
        Assert.Equal(ResourceState.Undefined, tracker.GetState(1, 0));
    }

    /// The states copy out and back, which is how a persistent resource carries a divergence
    /// across a frame.
    [Fact]
    public void TheStatesRoundTrip()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 2, ResourceState.Undefined);
        tracker.SetState(new RGSubresourceRange(0, 1, 0, 1), ResourceState.RenderTarget);

        List<ResourceState> copied = [];
        tracker.CopyStates(copied);
        Assert.Equal(2, copied.Count);

        SubresourceStateTracker restored =
            new SubresourceStateTracker(1, 2, ResourceState.Undefined);
        restored.InitFromStates(copied, ResourceState.Undefined);
        Assert.False(restored.IsUniform);
        Assert.Equal(ResourceState.RenderTarget, restored.GetState(0, 0));
        Assert.Equal(ResourceState.Undefined, restored.GetState(0, 1));
    }

    /// A uniform tracker copies out NOTHING, which is what says it is uniform.
    [Fact]
    public void AUniformTrackerCopiesNothing()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(2, 2, ResourceState.ShaderRead);

        List<ResourceState> copied = [];
        tracker.CopyStates(copied);
        Assert.Empty(copied);
    }

    /// A snapshot that does not MATCH this geometry falls back to the uniform state: the resource
    /// was reallocated at a different size, and the old states describe something that no longer
    /// exists.
    [Fact]
    public void AMismatchedSnapshotFallsBack()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 4, ResourceState.Undefined);

        List<ResourceState> wrongSize = [ResourceState.RenderTarget, ResourceState.RenderTarget];

        tracker.InitFromStates(wrongSize, ResourceState.ShaderRead);
        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.ShaderRead, tracker.UniformState);
    }

    /// A snapshot where everything agrees collapses on the way in.
    [Fact]
    public void AUniformSnapshotCollapsesOnRestore()
    {
        SubresourceStateTracker tracker =
            new SubresourceStateTracker(1, 2, ResourceState.Undefined);

        List<ResourceState> states = [ResourceState.RenderTarget, ResourceState.RenderTarget];

        tracker.InitFromStates(states, ResourceState.Undefined);
        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.RenderTarget, tracker.UniformState);
    }
}
