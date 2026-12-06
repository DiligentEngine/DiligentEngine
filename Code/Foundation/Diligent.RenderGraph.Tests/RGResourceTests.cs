using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The resource's own bookkeeping.
public class RGResourceTests
{
    [Fact]
    public void TrackingStartsCleared()
    {
        RenderGraphResource resource = new RenderGraphResource("Test", RGResourceType.Texture,
            RGResourceLifetime.Transient);

        Assert.Equal(0, resource.RefCount);
        Assert.False(resource.FirstWriter.IsValid);
        Assert.False(resource.LastReader.IsValid);
        Assert.Equal(-1, resource.FirstUsePass);
        Assert.Equal(-1, resource.LastUsePass);
        Assert.False(resource.Handle.IsValid, "no graph's until one adds it");
    }

    [Fact]
    public void ResettingClearsWhatTheCompileWorkedOut()
    {
        RenderGraphResource resource = new RenderGraphResource("Test", RGResourceType.Texture,
            RGResourceLifetime.Transient);
        resource.RefCount = 5;
        resource.FirstWriter = new PassHandle(2);
        resource.LastReader = new PassHandle(7);
        resource.FirstUsePass = 2;
        resource.LastUsePass = 7;

        resource.ResetTracking();

        Assert.Equal(0, resource.RefCount);
        Assert.False(resource.FirstWriter.IsValid);
        Assert.Equal(-1, resource.LastUsePass);
    }

    /// The totals come from the DESCRIPTOR before anything is allocated, which is what a
    /// subresource range resolves against during compile.
    [Fact]
    public void TheTotalsComeFromTheDescriptor()
    {
        RenderGraphResource resource = new RenderGraphResource("Cascades",
            RGResourceType.Texture, RGResourceLifetime.Transient);
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.Depth32Float, 1024, 1024);
        desc.MipLevelCount = 3;
        desc.ArrayLayerCount = 4;
        resource.TextureDesc = desc;

        Assert.Equal(3u, resource.TotalMipLevels);
        Assert.Equal(4u, resource.TotalArrayLayers);
    }

    /// A buffer has neither, and says one rather than nothing, so a range still resolves.
    [Fact]
    public void ABufferHasOneOfEach()
    {
        RenderGraphResource resource = new RenderGraphResource("Counts", RGResourceType.Buffer,
            RGResourceLifetime.Transient);
        Assert.Equal(1u, resource.TotalMipLevels);
        Assert.Equal(1u, resource.TotalArrayLayers);
    }

    /// Releasing does nothing for a resource the graph did not create: an imported or persistent
    /// one belongs to whoever made it.
    [Fact]
    public void ReleasingLeavesWhatTheGraphDoesNotOwn()
    {
        RenderGraphResource imported = new RenderGraphResource("Imported",
            RGResourceType.Texture, RGResourceLifetime.Imported);

        // Nothing to assert but that it does not fault, which is the whole point: a null device
        // with a non transient lifetime must return before it touches either.
        imported.ReleaseTransient(null);

        RenderGraphResource persistent = new RenderGraphResource("Persistent",
            RGResourceType.Texture, RGResourceLifetime.Persistent);
        persistent.ReleaseTransient(null);
    }

    /// Every resource was generation 1, so a handle kept from an earlier frame matched whatever
    /// later took its slot: the stale handle resolved to the wrong texture.
    [Fact]
    public void ASlotReusedAfterResetGivesItsNewResourceANewGeneration()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle first = graph.CreateTransient("First",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        graph.Reset();
        graph.BeginFrame(1);
        RGHandle second = graph.CreateTransient("Second",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        Assert.Equal(first.Index, second.Index);
        Assert.NotEqual(first.Generation, second.Generation);

        RGHandle found = graph.GetResource("Second");
        Assert.Equal(second.Index, found.Index);
        Assert.Equal(second.Generation, found.Generation);
    }
}
