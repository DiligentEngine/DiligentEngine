using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The value types: handles, access maths and subresource ranges.
public class RGTypeTests
{
    [Fact]
    public void HandlesCompareOnIndexAndGeneration()
    {
        Assert.Equal(new RGHandle(5, 1), new RGHandle(5, 1));
        Assert.NotEqual(new RGHandle(5, 1), new RGHandle(5, 2));
        Assert.NotEqual(new RGHandle(5, 1), new RGHandle(6, 1));
    }

    [Fact]
    public void AnInvalidHandleSaysSo()
    {
        Assert.False(RGHandle.Invalid.IsValid);
        Assert.True(new RGHandle(0, 1).IsValid, "index zero is a real resource");
        Assert.False(new RGHandle(0, 0).IsValid, "a zeroed handle names nothing");
        Assert.False(PassHandle.Invalid.IsValid);
        Assert.True(new PassHandle(0).IsValid);
    }

    /// A pass handle carries no generation: passes are rebuilt from nothing every frame, so there
    /// is no stale one to catch.
    [Fact]
    public void PassHandlesCompareOnIndexAlone()
    {
        Assert.Equal(new PassHandle(3), new PassHandle(3));
        Assert.NotEqual(new PassHandle(3), new PassHandle(4));
    }

    [Fact]
    public void ReadsAndWritesAreToldApart()
    {
        Assert.True(RGAccess.IsRead(RGAccessType.ReadTexture)
            && !RGAccess.IsWrite(RGAccessType.ReadTexture));
        Assert.True(RGAccess.IsRead(RGAccessType.ReadBuffer)
            && !RGAccess.IsWrite(RGAccessType.ReadBuffer));
        Assert.True(RGAccess.IsRead(RGAccessType.SampleDepthStencil));
        Assert.True(RGAccess.IsRead(RGAccessType.ReadCopySrc));

        Assert.True(RGAccess.IsWrite(RGAccessType.WriteColorTarget)
            && !RGAccess.IsRead(RGAccessType.WriteColorTarget));
        Assert.True(RGAccess.IsWrite(RGAccessType.WriteDepthTarget));
        Assert.True(RGAccess.IsWrite(RGAccessType.WriteStorage));
        Assert.True(RGAccess.IsWrite(RGAccessType.WriteCopyDst));

        // The read write ones are BOTH, which is what makes them a hazard with themselves.
        Assert.True(RGAccess.IsRead(RGAccessType.ReadWriteStorage)
            && RGAccess.IsWrite(RGAccessType.ReadWriteStorage));
        Assert.True(RGAccess.IsRead(RGAccessType.ReadWriteDepthTarget)
            && RGAccess.IsWrite(RGAccessType.ReadWriteDepthTarget));
        Assert.True(RGAccess.IsRead(RGAccessType.ReadWriteColorTarget)
            && RGAccess.IsWrite(RGAccessType.ReadWriteColorTarget));
    }

    [Fact]
    public void EachAccessNamesTheStateItNeeds()
    {
        Assert.Equal(ResourceState.ShaderRead,
            RGAccess.ToResourceState(RGAccessType.ReadTexture));
        Assert.Equal(ResourceState.ShaderRead,
            RGAccess.ToResourceState(RGAccessType.ReadBuffer));
        Assert.Equal(ResourceState.CopySrc, RGAccess.ToResourceState(RGAccessType.ReadCopySrc));
        Assert.Equal(ResourceState.RenderTarget,
            RGAccess.ToResourceState(RGAccessType.WriteColorTarget));
        Assert.Equal(ResourceState.DepthStencilWrite,
            RGAccess.ToResourceState(RGAccessType.WriteDepthTarget));
        Assert.Equal(ResourceState.ShaderWrite,
            RGAccess.ToResourceState(RGAccessType.WriteStorage));
        Assert.Equal(ResourceState.CopyDst, RGAccess.ToResourceState(RGAccessType.WriteCopyDst));
        Assert.Equal(ResourceState.DepthStencilWrite,
            RGAccess.ToResourceState(RGAccessType.ReadWriteDepthTarget));
        Assert.Equal(ResourceState.RenderTarget,
            RGAccess.ToResourceState(RGAccessType.ReadWriteColorTarget));

        // A read write storage needs BOTH, and one barrier into the pair beats two.
        Assert.Equal(ResourceState.ShaderWrite | ResourceState.ShaderRead,
            RGAccess.ToResourceState(RGAccessType.ReadWriteStorage));
    }

    /// Sampling depth is a read like any other, but into the DEPTH read layout: a depth format
    /// cannot be sampled from the ordinary shader read one.
    [Fact]
    public void SamplingDepthNeedsTheDepthReadLayout()
    {
        Assert.Equal(ResourceState.DepthStencilRead,
            RGAccess.ToResourceState(RGAccessType.SampleDepthStencil));
        Assert.Equal(ResourceState.DepthStencilRead,
            RGAccess.ToResourceState(RGAccessType.ReadDepthStencil));
        Assert.NotEqual(RGAccess.ToResourceState(RGAccessType.ReadTexture),
            RGAccess.ToResourceState(RGAccessType.SampleDepthStencil));
    }

    /// A default range is EVERYTHING, so a caller that does not care about subresources never has
    /// to say so.
    [Fact]
    public void ADefaultRangeIsTheWholeResource()
    {
        Assert.True(RGSubresourceRange.All.IsAll);
        Assert.True(new RGSubresourceRange().IsAll);

        // And `default` too, which is what the builder's parameters rely on: every field of this
        // struct initialises to nought, so the zeroed value and All are the same value.
        Assert.True(default(RGSubresourceRange).IsAll);
        Assert.False(new RGSubresourceRange(0, 1, 0, 1).IsAll,
            "a count of one is not all of them");
    }

    [Fact]
    public void RangesOverlapWhenTheyShareASubresource()
    {
        RGSubresourceRange firstLayer = new RGSubresourceRange(0, 1, 0, 1);
        RGSubresourceRange secondLayer = new RGSubresourceRange(0, 1, 1, 1);
        RGSubresourceRange bothLayers = new RGSubresourceRange(0, 1, 0, 2);

        Assert.False(firstLayer.Overlaps(secondLayer, 1, 4), "different cascades do not");
        Assert.True(firstLayer.Overlaps(bothLayers, 1, 4));
        Assert.True(bothLayers.Overlaps(secondLayer, 1, 4));
        Assert.True(firstLayer.Overlaps(firstLayer, 1, 4));
    }

    /// An OPEN ENDED count resolves against the totals, so a range meaning everything really does
    /// overlap the last layer.
    [Fact]
    public void AnOpenEndedRangeResolvesAgainstTheTotals()
    {
        RGSubresourceRange everything = RGSubresourceRange.All;
        RGSubresourceRange lastLayer = new RGSubresourceRange(0, 1, 3, 1);

        Assert.True(everything.Overlaps(lastLayer, 1, 4));
        Assert.True(lastLayer.Overlaps(everything, 1, 4));

        // With only one layer in the resource, the fourth is past the end and cannot overlap.
        Assert.False(everything.Overlaps(lastLayer, 1, 1));
    }

    [Fact]
    public void AnAccessAnswersForItsOwnType()
    {
        RGResourceAccess read = new RGResourceAccess(new RGHandle(0, 0),
            RGAccessType.ReadTexture);
        RGResourceAccess write = new RGResourceAccess(new RGHandle(0, 0),
            RGAccessType.WriteColorTarget);

        Assert.True(read.IsRead && !read.IsWrite);
        Assert.True(write.IsWrite && !write.IsRead);
        Assert.Equal(ResourceState.RenderTarget, write.ToResourceState());
    }
}
