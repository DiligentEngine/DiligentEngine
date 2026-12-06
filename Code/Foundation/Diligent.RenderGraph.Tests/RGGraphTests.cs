using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// Declaring resources and passes, and what the graph then knows about them.
///
/// No device: everything here is about the declarations, which is exactly what compiling without
/// an encoder is for.
public class RGGraphTests
{
    [Fact]
    public void ATransientGetsAValidHandle()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGHandle handle = graph.CreateTransient("Test",
            new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.FullSize));
        Assert.True(handle.IsValid);
        Assert.Equal(1, graph.ResourceCount);
    }

    [Fact]
    public void EachResourceGetsItsOwnHandle()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGHandle color = graph.CreateTransient("A",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle depth = graph.CreateTransient("B",
            new RGTextureDesc(TextureFormat.Depth32Float));

        Assert.NotEqual(color, depth);
        Assert.Equal(2, graph.ResourceCount);
    }

    [Fact]
    public void ResourcesAreFoundByName()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGHandle color = graph.CreateTransient("SceneColor",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        Assert.Equal(color, graph.GetResource("SceneColor"));
        Assert.False(graph.GetResource("NoSuchThing").IsValid);
    }

    [Fact]
    public void PassesAreCounted()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Pass1", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("Pass2", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.NeverCull();
        });

        Assert.Equal(2, graph.PassCount);
    }

    /// The output size is what a relative transient resolves against, so changing it changes what
    /// gets allocated.
    [Fact]
    public void TheOutputSizeDrivesResolution()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.SetOutputSize(800, 600);
        graph.BeginFrame(0);

        Assert.Equal(800u, graph.OutputWidth);
        Assert.Equal(600u, graph.OutputHeight);

        RGHandle handle = graph.CreateTransient("Half",
            new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.HalfSize));
        RenderGraphResource resource = graph.Resources[(int)handle.Index]!;
        Assert.Equal(400u, resource.TextureDesc.Width);
        Assert.Equal(300u, resource.TextureDesc.Height);
    }

    [Fact]
    public void AnImportedTargetKeepsItsFinalState()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGHandle handle = graph.ImportTarget("Backbuffer", TextureHandle.Invalid,
            TextureViewHandle.Invalid, ResourceState.Present);
        Assert.True(handle.IsValid);

        RenderGraphResource resource = graph.Resources[(int)handle.Index]!;
        Assert.Equal(RGResourceLifetime.Imported, resource.Lifetime);
        Assert.Equal(ResourceState.Present, resource.FinalState!.Value);
    }

    /// An import that does not say what state it is in assumes UNDEFINED for a null texture, which
    /// is the honest answer rather than a guess.
    [Fact]
    public void AnImportWithoutACurrentStateStartsUndefined()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGHandle handle = graph.ImportTarget("Imported", TextureHandle.Invalid,
            TextureViewHandle.Invalid);
        Assert.Equal(ResourceState.Undefined,
            graph.Resources[(int)handle.Index]!.LastKnownState);

        RGHandle stated = graph.ImportTarget("Stated", TextureHandle.Invalid,
            TextureViewHandle.Invalid, null, ResourceState.ShaderRead);
        Assert.Equal(ResourceState.ShaderRead,
            graph.Resources[(int)stated.Index]!.LastKnownState);
    }

    /// A reset keeps the PERSISTENT resources and drops everything else, which is what a second
    /// view rendered in the same frame needs.
    [Fact]
    public void ResetKeepsThePersistentResources()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        _ = graph.CreateTransient("Transient", new RGTextureDesc(TextureFormat.RGBA8Unorm));
        _ = graph.RegisterPersistent("History", TextureHandle.Invalid,
            TextureViewHandle.Invalid);
        Assert.Equal(2, graph.ResourceCount);

        graph.Reset();
        Assert.Equal(1, graph.ResourceCount);
        Assert.True(graph.GetResource("History").IsValid);
        Assert.False(graph.GetResource("Transient").IsValid);
    }

    /// A recycled slot bumps nothing, so a handle from the last frame must NOT resolve to whatever
    /// took its place.
    [Fact]
    public void AStaleHandleDoesNotResolve()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle stale = graph.CreateTransient("First",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        graph.BeginFrame(1);
        _ = graph.CreateTransient("Second", new RGTextureDesc(TextureFormat.RGBA8Unorm));

        // The slot was reused, and the graph answers about the resource that is there now.
        Assert.Equal(RGHandle.Invalid, graph.GetResource("First"));
        Assert.False(graph.GetTexture(stale).IsValid);
    }

    [Fact]
    public void APassCanOverrideItsViewport()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Split", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetViewport(10, 20, 300, 400);
            _ = builder.NeverCull();
        });

        RenderGraphPass pass = graph.Passes[0];
        Assert.True(pass.HasViewport);
        Assert.Equal(10, pass.ViewportX);
        Assert.Equal(20, pass.ViewportY);
        Assert.Equal(300u, pass.ViewportWidth);
        Assert.Equal(400u, pass.ViewportHeight);
    }

    /// Without one, a pass covers the WHOLE attachment, which is what the graph works out at
    /// execution time rather than something the pass records.
    [Fact]
    public void APassWithoutAViewportOverrideHasNone()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Full", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        RenderGraphPass pass = graph.Passes[0];
        Assert.False(pass.HasViewport);
        Assert.Equal(0u, pass.ViewportWidth);
        Assert.Equal(0u, pass.ViewportHeight);
    }

    /// A graph with no passes compiles to nothing rather than failing.
    [Fact]
    public void AnEmptyGraphCompiles()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        Assert.True(graph.Compile().IsOk);
        Assert.True(graph.ExecutionOrder.IsEmpty);
        Assert.True(graph.Execute(null).IsOk,
            "and executing with no encoder is a compile");
    }

    /// A ping pong resource hands back this frame's slot and last frame's, and the swap moves them
    /// along.
    [Fact]
    public void PingPongSwapsItsSlots()
    {
        using NullDevice device = new NullDevice();
        TextureHandle first = device.MakeTexture(4, 4, "RGGraphTests.PingPongSwapsItsSlots");
        TextureHandle second = device.MakeTexture(4, 4, "RGGraphTests.PingPongSwapsItsSlots");
        TextureViewHandle firstView = device.MakeView(first,
            "RGGraphTests.PingPongSwapsItsSlots");
        TextureViewHandle secondView = device.MakeView(second,
            "RGGraphTests.PingPongSwapsItsSlots");

        using RenderGraph graph = new RenderGraph(device.Device);
        graph.BeginFrame(0);
        RGHandle handle = graph.RegisterPersistentPingPong("History", first, second, firstView,
            secondView);

        Assert.Equal(first, graph.GetTexture(handle));
        graph.SwapPingPong(handle);
        Assert.Equal(second, graph.GetTexture(handle));
        graph.SwapPingPong(handle);
        Assert.Equal(first, graph.GetTexture(handle));
    }

    /// A handle reaches nothing once the graph recycles its resource, nor in another graph, though
    /// both name the same slot.
    [Fact]
    public void AHandleReachesNothingOnceRecycledNorInAnotherGraph()
    {
        using RenderGraph graph = new RenderGraph(null);
        using RenderGraph other = new RenderGraph(null);
        BufferHandle bufferA = new BufferHandle(3, 1);
        BufferHandle bufferB = new BufferHandle(5, 1);
        graph.BeginFrame(0);
        other.BeginFrame(0);
        RGHandle mine = graph.ImportBuffer("Mine", bufferA);
        RGHandle theirs = other.ImportBuffer("Theirs", bufferB);
        Assert.Equal(mine.Index, theirs.Index);
        Assert.Equal(bufferA, graph.GetBuffer(mine));
        Assert.False(graph.GetBuffer(theirs).IsValid,
            "another graph's handle: its pool differs");

        graph.Reset();
        graph.BeginFrame(1);
        RGHandle next = graph.ImportBuffer("Next", bufferB);
        Assert.Equal(mine.Index, next.Index);
        Assert.False(graph.GetBuffer(mine).IsValid, "kept past the recycle: names nothing");
        Assert.Equal(bufferB, graph.GetBuffer(next));
    }
}
