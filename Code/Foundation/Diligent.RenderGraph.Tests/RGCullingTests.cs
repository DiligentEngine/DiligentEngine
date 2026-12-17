using System;
using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// Culling, dependency building and ordering: the whole of compile, with no device.
public class RGCullingTests
{
    private static int OrderOf(RenderGraph graph, string name)
    {
        foreach (RenderGraphPass pass in graph.Passes)
        {
            if (string.Equals(pass.Name, name, StringComparison.Ordinal))
            {
                return pass.ExecutionOrder;
            }
        }

        return -1;
    }

    private static bool IsCulled(RenderGraph graph, string name)
    {
        foreach (RenderGraphPass pass in graph.Passes)
        {
            if (string.Equals(pass.Name, name, StringComparison.Ordinal))
            {
                return pass.IsCulled;
            }
        }

        return true;
    }

    /// A pass nothing consumes is CULLED: the work would go into a texture that is thrown away.
    [Fact]
    public void APassNothingConsumesIsCulled()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle unused = graph.CreateTransient("Unused",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Orphan",
            builder => builder.SetColorTarget(0, unused, LoadOp.Clear, StoreOp.Store));

        Assert.True(graph.Compile().IsOk);
        Assert.True(IsCulled(graph, "Orphan"));
        Assert.Equal(1, graph.CulledPassCount);
    }

    [Fact]
    public void NeverCullKeepsAPass()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle unused = graph.CreateTransient("Unused",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Kept", builder =>
        {
            _ = builder.SetColorTarget(0, unused, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.False(IsCulled(graph, "Kept"));
        Assert.Equal(0, graph.CulledPassCount);
    }

    /// A pass that does something the graph CANNOT SEE says so, and is kept for the same reason.
    [Fact]
    public void SideEffectsKeepAPass()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        _ = graph.AddComputePass("Readback", builder => builder.HasSideEffects());

        Assert.True(graph.Compile().IsOk);
        Assert.False(IsCulled(graph, "Readback"));
    }

    /// A live pass keeps ALIVE whatever produced what it reads, and that propagates back up the
    /// chain until it settles.
    [Fact]
    public void CullingPropagatesBackwardThroughTheChain()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle first = graph.CreateTransient("First",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle second = graph.CreateTransient("Second",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle final = graph.CreateTransient("Final",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("A",
            builder => builder.SetColorTarget(0, first, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("B", builder =>
        {
            _ = builder.ReadTexture(first);
            _ = builder.SetColorTarget(0, second, LoadOp.Clear, StoreOp.Store);
        });
        _ = graph.AddRenderPass("C", builder =>
        {
            _ = builder.ReadTexture(second);
            _ = builder.SetColorTarget(0, final, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.False(IsCulled(graph, "A"), "kept because B needs it");
        Assert.False(IsCulled(graph, "B"));
        Assert.False(IsCulled(graph, "C"));
    }

    /// A pass writing an IMPORTED resource that was promised a final state stays: the promise is
    /// to whoever owns that resource rather than to the graph.
    [Fact]
    public void APromisedFinalStateKeepsItsWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", TextureHandle.Invalid,
            TextureViewHandle.Invalid, ResourceState.Present);

        _ = graph.AddRenderPass("Present",
            builder => builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store));

        Assert.True(graph.Compile().IsOk);
        Assert.False(IsCulled(graph, "Present"));
    }

    // ---- dependencies ----

    /// A read depends on the pass that WROTE what it reads, which is what turns declarations into
    /// an order.
    [Fact]
    public void AReaderIsOrderedAfterItsWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle output = graph.CreateTransient("Output",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Writer",
            builder => builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("Reader", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.Equal(2, graph.ExecutionOrder.Length);
        Assert.True(OrderOf(graph, "Writer") < OrderOf(graph, "Reader"));
    }

    /// Several readers of one resource all follow the writer, and none of them depends on each
    /// other.
    [Fact]
    public void SeveralReadersAllFollowTheWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle shared = graph.CreateTransient("Shared",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle firstOut = graph.CreateTransient("FirstOut",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle secondOut = graph.CreateTransient("SecondOut",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Writer",
            builder => builder.SetColorTarget(0, shared, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("ReaderA", builder =>
        {
            _ = builder.ReadTexture(shared);
            _ = builder.SetColorTarget(0, firstOut, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("ReaderB", builder =>
        {
            _ = builder.ReadTexture(shared);
            _ = builder.SetColorTarget(0, secondOut, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "Writer") < OrderOf(graph, "ReaderA"));
        Assert.True(OrderOf(graph, "Writer") < OrderOf(graph, "ReaderB"));
    }

    /// Writes to DIFFERENT subresources are independent, and a reader of the whole resource still
    /// comes after both.
    [Fact]
    public void SubresourceWritesAreIndependentAndTheReaderComesLast()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        RGTextureDesc desc = new RGTextureDesc(TextureFormat.Depth32Float, 1024, 1024);
        desc.ArrayLayerCount = 4;
        RGHandle cascades = graph.CreateTransient("Cascades", desc);
        RGHandle output = graph.CreateTransient("Output",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Cascade0",
            builder => builder.SetDepthTarget(cascades, LoadOp.Clear, StoreOp.Store,
                Depth.ClearValue, new RGSubresourceRange(0, 1, 0, 1)));
        _ = graph.AddRenderPass("Cascade1",
            builder => builder.SetDepthTarget(cascades, LoadOp.Clear, StoreOp.Store,
                Depth.ClearValue, new RGSubresourceRange(0, 1, 1, 1)));
        _ = graph.AddRenderPass("Shade", builder =>
        {
            _ = builder.SampleDepth(cascades);
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "Shade") > OrderOf(graph, "Cascade0"));
        Assert.True(OrderOf(graph, "Shade") > OrderOf(graph, "Cascade1"));

        // Neither cascade waits on the other: they touch different layers.
        foreach (RenderGraphPass pass in graph.Passes)
        {
            if (string.Equals(pass.Name, "Cascade1", StringComparison.Ordinal))
            {
                Assert.Empty(pass.Dependencies);
            }
        }
    }

    /// LOADING an attachment is a read, so it orders after whoever wrote it even though the pass
    /// declared no read at all.
    [Fact]
    public void LoadingAnAttachmentOrdersAfterItsWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Clear",
            builder => builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("Overlay", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "Clear") < OrderOf(graph, "Overlay"));
    }

    /// The same for depth.
    [Fact]
    public void LoadingADepthAttachmentOrdersAfterItsWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle depth = graph.CreateTransient("Depth",
            new RGTextureDesc(TextureFormat.Depth32Float));

        _ = graph.AddRenderPass("Prepass",
            builder => builder.SetDepthTarget(depth, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("Forward", builder =>
        {
            _ = builder.SetDepthTarget(depth, LoadOp.Load, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "Prepass") < OrderOf(graph, "Forward"));
    }

    /// A chain of writers and readers comes out in one order.
    [Fact]
    public void AChainOrdersEndToEnd()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle a = graph.CreateTransient("A", new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle b = graph.CreateTransient("B", new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle c = graph.CreateTransient("C", new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("First",
            builder => builder.SetColorTarget(0, a, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("Second", builder =>
        {
            _ = builder.ReadTexture(a);
            _ = builder.SetColorTarget(0, b, LoadOp.Clear, StoreOp.Store);
        });
        _ = graph.AddRenderPass("Third", builder =>
        {
            _ = builder.ReadTexture(b);
            _ = builder.SetColorTarget(0, c, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "First") < OrderOf(graph, "Second"));
        Assert.True(OrderOf(graph, "Second") < OrderOf(graph, "Third"));
    }

    /// An EXPLICIT dependency orders two passes that share no resource at all.
    [Fact]
    public void AnExplicitDependencyOrdersUnrelatedPasses()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        PassHandle first = graph.AddComputePass("First",
            builder => builder.HasSideEffects());
        _ = graph.AddComputePass("Second", builder =>
        {
            _ = builder.DependsOn(first);
            _ = builder.HasSideEffects();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.True(OrderOf(graph, "First") < OrderOf(graph, "Second"));
    }

    /// A CYCLE is a declaration error, and compiling says so rather than running some of it.
    [Fact]
    public void ACycleFailsToCompile()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        PassHandle first = graph.AddComputePass("First",
            builder => builder.HasSideEffects());
        PassHandle second = graph.AddComputePass("Second", builder =>
        {
            _ = builder.DependsOn(first);
            _ = builder.HasSideEffects();
        });

        // Close the loop by hand: no builder can express this, which is the point.
        graph.Passes[0].Dependencies.Add(second);

        Assert.True(graph.Compile().IsError);
    }

    /// A pass that overwrites a resource comes after the earlier passes that read it (write after
    /// read), even with no inputs of its own and the reader waiting on something else: here the
    /// reader waits on "Lit" while "Overwrite" is free to run at once.
    [Fact]
    public void ALaterOverwriteWaitsForAnEarlierReader()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle lit = graph.CreateTransient("Lit",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle history = graph.ImportTarget("History", TextureHandle.Invalid,
            TextureViewHandle.Invalid);
        RGHandle output = graph.CreateTransient("Out",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Light", builder =>
        {
            _ = builder.SetColorTarget(0, lit, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("Resolve", builder =>
        {
            _ = builder.ReadTexture(lit);

            // Last frame's content.
            _ = builder.ReadTexture(history);
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("Overwrite", builder =>
        {
            _ = builder.SetColorTarget(0, history, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.Equal(3, graph.ExecutionOrder.Length);
        Assert.True(OrderOf(graph, "Light") < OrderOf(graph, "Resolve"));
        Assert.True(OrderOf(graph, "Resolve") < OrderOf(graph, "Overwrite"));
    }

    /// Two passes that overwrite one resource keep their declared order (write after write), so
    /// the later declaration's content is what follows: the first writer waits on "Input", the
    /// second does not.
    [Fact]
    public void TwoOverwritesOfOneResourceKeepTheirDeclaredOrder()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle input = graph.CreateTransient("Input",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle target = graph.ImportTarget("Target", TextureHandle.Invalid,
            TextureViewHandle.Invalid);

        _ = graph.AddRenderPass("MakeInput", builder =>
        {
            _ = builder.SetColorTarget(0, input, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("FirstWrite", builder =>
        {
            _ = builder.ReadTexture(input);
            _ = builder.SetColorTarget(0, target, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });
        _ = graph.AddRenderPass("SecondWrite", builder =>
        {
            _ = builder.SetColorTarget(0, target, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.Equal(3, graph.ExecutionOrder.Length);
        Assert.True(OrderOf(graph, "MakeInput") < OrderOf(graph, "FirstWrite"));
        Assert.True(OrderOf(graph, "FirstWrite") < OrderOf(graph, "SecondWrite"));
    }

    /// A reader of a range written in parts depends on every part's writer, not the nearest alone:
    /// three cascades a layer each, read whole, leave the reader unordered against the first two
    /// when only the nearest writer is taken.
    [Fact]
    public void AReaderOfARangeWrittenInPartsDependsOnEveryPartsWriter()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.Depth32Float, 1024, 1024);
        desc.ArrayLayerCount = 4;
        RGHandle atlas = graph.CreateTransient("ShadowAtlas", desc);
        string[] names = ["Cascade0", "Cascade1", "Cascade2"];

        // Three cascades, a layer each; layer 3 never written.
        for (uint layer = 0; layer < 3; layer++)
        {
            uint thisLayer = layer;
            _ = graph.AddRenderPass(names[layer], builder =>
            {
                _ = builder.SetDepthTarget(atlas, LoadOp.Clear, StoreOp.Store, Depth.ClearValue,
                    new RGSubresourceRange(0, 1, thisLayer, 1));
                _ = builder.NeverCull();
            });
        }

        _ = graph.AddRenderPass("Forward", builder =>
        {
            _ = builder.SampleDepth(atlas);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        RenderGraphPass forward = graph.Passes[3];
        Assert.Equal("Forward", forward.Name);
        bool[] needs = [false, false, false];
        foreach (PassHandle dependency in forward.Dependencies)
        {
            if (dependency.Index < 3)
            {
                needs[(int)dependency.Index] = true;
            }
        }

        Assert.True(needs[0], "the first cascade's writer");
        Assert.True(needs[1], "the second's");
        Assert.True(needs[2], "and the nearest");
    }

    /// A reader of mip 2 to the end keeps the writer of mip 2: culling read a count of 0 ("to the
    /// end") against one mip, so a read from mip 2 onward met no writer past mip 0 and the pass
    /// that wrote mip 2 was culled.
    [Fact]
    public void AReaderOfMip2ToTheEndKeepsTheWriterOfMip2()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.RGBA16Float, 64, 64);
        desc.MipLevelCount = 4;
        RGHandle pyramid = graph.CreateTransient("Pyramid", desc);
        RGHandle output = graph.CreateTransient("Out",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddComputePass("WriteMip2",
            builder => builder.WriteStorage(pyramid, new RGSubresourceRange(2, 1, 0, 1)));
        _ = graph.AddRenderPass("ReadFromMip2", builder =>
        {
            _ = builder.ReadTexture(pyramid, new RGSubresourceRange(2, 0, 0, 1));
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
        });

        Assert.True(graph.Compile().IsOk);
        Assert.Equal(0, graph.CulledPassCount);
    }

    /// A chain of `length` passes, each reading what the one before it wrote, the last one kept.
    private static void DeclareChain(RenderGraph graph, int length)
    {
        graph.BeginFrame(0);
        RGHandle previous = RGHandle.Invalid;
        for (int i = 0; i < length; i++)
        {
            RGHandle read = previous;
            RGHandle written = graph.CreateTransient($"Target{i}",
                new RGTextureDesc(TextureFormat.RGBA8Unorm));
            bool last = i == (length - 1);
            _ = graph.AddRenderPass($"Pass{i}", builder =>
            {
                if (read.IsValid)
                {
                    _ = builder.ReadTexture(read);
                }

                _ = builder.SetColorTarget(0, written, LoadOp.Clear, StoreOp.Store);
                if (last)
                {
                    _ = builder.NeverCull();
                }
            });
            previous = written;
        }
    }

    /// Compiling happens every frame, so what it works in is kept and it makes no garbage.
    [Fact]
    public void CompilingAgainAllocatesNothing()
    {
        using RenderGraph graph = new RenderGraph(null);
        DeclareChain(graph, 6);
        Assert.True(graph.Compile().IsOk);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool compiled = graph.Compile().IsOk;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(compiled);
        Assert.Equal(0, allocated);
    }

    /// What is kept from a longer frame is not read by a shorter one, nor the other way.
    [Fact]
    public void AFrameOfAnotherLengthOrdersItsOwnPasses()
    {
        using RenderGraph graph = new RenderGraph(null);
        foreach (int length in new[] { 5, 2, 7 })
        {
            DeclareChain(graph, length);
            Assert.True(graph.Compile().IsOk);
            Assert.Equal(0, graph.CulledPassCount);
            for (int i = 0; i < length; i++)
            {
                Assert.Equal(i, OrderOf(graph, $"Pass{i}"));
                Assert.Equal((i == 0) ? 0 : 1, graph.Passes[i].Dependencies.Count);
            }
        }
    }
}
