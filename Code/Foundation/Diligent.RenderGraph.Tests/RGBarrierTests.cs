using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The barrier solver, driven directly: what it emits, and what it does not.
public class RGBarrierTests
{
    /// A device, some textures, and the resources over them, torn down together.
    private sealed class Fixture : IDisposable
    {
        private readonly List<TextureHandle> m_textures = [];
        private readonly List<RenderGraphResource?> m_resources = [];
        private IBackend? m_backend;

        public Fixture()
        {
            IBackend backend = NullRhi.CreateBackend();
            m_backend = backend;
            Device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        }

        public IDevice Device { get; }

        public RecordingEncoder Encoder { get; } = new RecordingEncoder();

        public BarrierSolver Solver { get; } = new BarrierSolver();

        public ReadOnlySpan<RenderGraphResource?> Resources =>
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_resources);

        public TextureHandle MakeTexture(uint mips = 1, uint layers = 1)
        {
            TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64);
            desc.Label = "RGBarrierTests.Fixture.this";
            desc.MipLevelCount = mips;
            desc.ArrayLayerCount = layers;

            TextureHandle texture = Device.CreateTexture(desc).Value;
            m_textures.Add(texture);
            return texture;
        }

        /// A resource over a texture. The FIXTURE owns it.
        public RenderGraphResource AddResource(string name, TextureHandle texture,
            RGResourceLifetime lifetime = RGResourceLifetime.Imported)
        {
            RenderGraphResource resource = new RenderGraphResource(name,
                RGResourceType.Texture, lifetime);
            resource.Texture = texture;
            resource.TakeExtent(Device);
            m_resources.Add(resource);
            return resource;
        }

        public void Dispose()
        {
            for (int i = 0; i < m_textures.Count; i++)
            {
                TextureHandle texture = m_textures[i];
                Device.DestroyTexture(ref texture);
            }

            m_textures.Clear();
            m_resources.Clear();
            Device.Destroy();
            if (m_backend != null)
            {
                m_backend.Destroy();
                m_backend = null;
            }
        }
    }

    private static RGResourceAccess Access(uint index, RGAccessType type) =>
        Access(index, type, RGSubresourceRange.All);

    private static RGResourceAccess Access(uint index, RGAccessType type,
        RGSubresourceRange subresource) =>
        new RGResourceAccess(new RGHandle(index, 1), type, subresource);

    /// A pass carrying one access.
    private static RenderGraphPass PassWith(string name, RGResourceAccess access)
    {
        RenderGraphPass pass = new RenderGraphPass(name, RGPassType.Render);
        pass.Accesses.Add(access);
        return pass;
    }

    /// Two handles onto the SAME texture agree about its state, so the second one transitions from
    /// what the first left rather than from nothing.
    [Fact]
    public void TwoHandlesOntoOneTextureShareItsState()
    {
        using Fixture fixture = new Fixture();
        TextureHandle shadow = fixture.MakeTexture();
        _ = fixture.AddResource("ShadowWrite", shadow);
        _ = fixture.AddResource("ShadowRead", shadow);

        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass writer = PassWith("ShadowPass",
            Access(0, RGAccessType.WriteDepthTarget));
        fixture.Solver.EmitBarriers(writer, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass reader = PassWith("ForwardPass", Access(1, RGAccessType.ReadTexture));
        fixture.Solver.EmitBarriers(reader, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(ResourceState.DepthStencilWrite,
            fixture.Encoder.TextureBarriers[0].OldState);
        Assert.Equal(ResourceState.ShaderRead, fixture.Encoder.TextureBarriers[0].NewState);
        Assert.Equal(shadow, fixture.Encoder.TextureBarriers[0].Texture);
    }

    [Fact]
    public void AReadAfterAWriteTransitions()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Color", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass writer = PassWith("Write", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(writer, fixture.Resources, fixture.Encoder);
        Assert.Equal(ResourceState.RenderTarget, fixture.Encoder.TextureBarriers[0].NewState);
        fixture.Encoder.Clear();

        RenderGraphPass reader = PassWith("Read", Access(0, RGAccessType.ReadTexture));
        fixture.Solver.EmitBarriers(reader, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(ResourceState.RenderTarget, fixture.Encoder.TextureBarriers[0].OldState);
        Assert.Equal(ResourceState.ShaderRead, fixture.Encoder.TextureBarriers[0].NewState);
    }

    [Fact]
    public void AComputeWriteThenARenderReadTransitions()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Storage", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass compute = PassWith("Compute", Access(0, RGAccessType.WriteStorage));
        fixture.Solver.EmitBarriers(compute, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass render = PassWith("Render", Access(0, RGAccessType.ReadTexture));
        fixture.Solver.EmitBarriers(render, fixture.Resources, fixture.Encoder);

        Assert.Equal(ResourceState.ShaderWrite, fixture.Encoder.TextureBarriers[0].OldState);
        Assert.Equal(ResourceState.ShaderRead, fixture.Encoder.TextureBarriers[0].NewState);
    }

    /// NOTHING is emitted when the resource is already where it needs to be: a barrier is a
    /// pipeline stall, and one that changes nothing is pure cost.
    [Fact]
    public void NothingIsEmittedWhenTheStateAlreadyMatches()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Color", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass first = PassWith("First", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(first, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass second = PassWith("Second", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(second, fixture.Resources, fixture.Encoder);

        Assert.Empty(fixture.Encoder.TextureBarriers);
        Assert.Equal(0, fixture.Encoder.GroupCount);
    }

    /// A READ WRITE access barriers even when the state already matches: the hazard is between the
    /// two uses of it, not between two states.
    [Fact]
    public void AReadWriteAccessBarriersAgainstItself()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Storage", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass first = PassWith("First", Access(0, RGAccessType.ReadWriteStorage));
        fixture.Solver.EmitBarriers(first, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass second = PassWith("Second", Access(0, RGAccessType.ReadWriteStorage));
        fixture.Solver.EmitBarriers(second, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
    }

    /// Writing individual layers emits ONE BARRIER PER LAYER, because the layers no longer agree
    /// and a whole resource barrier would claim they do.
    [Fact]
    public void PerLayerWritesEmitPerLayerBarriers()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Cascades", fixture.MakeTexture(1, 4));
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass first = PassWith("Cascade0", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 0, 1)));
        fixture.Solver.EmitBarriers(first, fixture.Resources, fixture.Encoder);
        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(0u, fixture.Encoder.TextureBarriers[0].BaseArrayLayer);
        fixture.Encoder.Clear();

        RenderGraphPass second = PassWith("Cascade1", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 1, 1)));
        fixture.Solver.EmitBarriers(second, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(1u, fixture.Encoder.TextureBarriers[0].BaseArrayLayer);
        Assert.Equal(1u, fixture.Encoder.TextureBarriers[0].ArrayLayerCount);
    }

    /// The solver keeps its texture trackers between frames. One that tracked a texture whose
    /// layers disagreed starts the next frame's texture as a new one would: its size, and one
    /// state throughout.
    [Fact]
    public void ATrackerUsedAgainStartsAsANewOne()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Cascades", fixture.MakeTexture(1, 4));
        fixture.Solver.Reset(fixture.Resources);
        RenderGraphPass write = PassWith("WriteOne", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 1, 1)));
        fixture.Solver.EmitBarriers(write, fixture.Resources, fixture.Encoder);
        TextureHandle cascades = fixture.Resources[0]!.Texture;
        SubresourceStateTracker? first = fixture.Solver.GetTextureTracker(cascades);
        Assert.NotNull(first);
        Assert.False(first.IsUniform);

        RenderGraphResource color = new RenderGraphResource("Color", RGResourceType.Texture,
            RGResourceLifetime.Transient);
        color.Texture = fixture.MakeTexture(2, 1);
        color.TakeExtent(fixture.Device);
        RenderGraphResource?[] next = [color];
        fixture.Solver.Reset(next);

        SubresourceStateTracker? tracker = fixture.Solver.GetTextureTracker(color.Texture);
        Assert.Same(first, tracker);
        Assert.Null(fixture.Solver.GetTextureTracker(cascades));
        Assert.NotNull(tracker);
        Assert.True(tracker.IsUniform);
        Assert.Equal(ResourceState.Undefined, tracker.UniformState);
        Assert.Equal(2u, tracker.MipCount);
        Assert.Equal(1u, tracker.LayerCount);
    }

    /// Reading the WHOLE of a resource whose layers disagree emits one barrier per layer that
    /// needs it, since each is coming from somewhere different.
    [Fact]
    public void AWholeResourceReadOverDivergedLayersSplits()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Cascades", fixture.MakeTexture(1, 4));
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass write = PassWith("WriteOne", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 1, 1)));
        fixture.Solver.EmitBarriers(write, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass read = PassWith("ReadAll",
            Access(0, RGAccessType.SampleDepthStencil));
        fixture.Solver.EmitBarriers(read, fixture.Resources, fixture.Encoder);

        // Every layer moves to the depth read layout: three from undefined, one from written.
        Assert.Equal(4, fixture.Encoder.TextureBarriers.Count);
        foreach (TextureBarrier barrier in fixture.Encoder.TextureBarriers)
        {
            Assert.Equal(ResourceState.DepthStencilRead, barrier.NewState);
            Assert.Equal(1u, barrier.ArrayLayerCount);
        }
    }

    /// Once every layer has been written the same way, the tracker COLLAPSES back to uniform and
    /// the next transition is a single barrier again.
    [Fact]
    public void WritingEveryLayerCollapsesBackToUniform()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Cascades", fixture.MakeTexture(1, 2));
        fixture.Solver.Reset(fixture.Resources);

        for (uint layer = 0; layer < 2; layer++)
        {
            RenderGraphPass pass = PassWith("Cascade", Access(0,
                RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, layer, 1)));
            fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        }

        fixture.Encoder.Clear();

        RenderGraphPass read = PassWith("Read", Access(0, RGAccessType.SampleDepthStencil));
        fixture.Solver.EmitBarriers(read, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(ResourceState.DepthStencilWrite,
            fixture.Encoder.TextureBarriers[0].OldState);
    }

    [Fact]
    public void PerMipStatesAreTrackedSeparately()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Chain", fixture.MakeTexture(4, 1));
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass write = PassWith("WriteMip1", Access(0,
            RGAccessType.WriteColorTarget, new RGSubresourceRange(1, 1, 0, 1)));
        fixture.Solver.EmitBarriers(write, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass read = PassWith("ReadMip1", Access(0, RGAccessType.ReadTexture,
            new RGSubresourceRange(1, 1, 0, 1)));
        fixture.Solver.EmitBarriers(read, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(1u, fixture.Encoder.TextureBarriers[0].BaseMipLevel);
        Assert.Equal(ResourceState.RenderTarget, fixture.Encoder.TextureBarriers[0].OldState);
    }

    /// Accesses that do not OVERLAP emit no barrier against each other: two passes writing
    /// different cascades are not a hazard.
    [Fact]
    public void NonOverlappingAccessesDoNotBarrierEachOther()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Cascades", fixture.MakeTexture(1, 4));
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass write = PassWith("Cascade0", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 0, 1)));
        fixture.Solver.EmitBarriers(write, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        RenderGraphPass read = PassWith("ReadCascade2", Access(0,
            RGAccessType.SampleDepthStencil, new RGSubresourceRange(0, 1, 2, 1)));
        fixture.Solver.EmitBarriers(read, fixture.Resources, fixture.Encoder);

        // One barrier, for the layer being read, and it comes from UNDEFINED rather than from the
        // write to a different layer.
        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(2u, fixture.Encoder.TextureBarriers[0].BaseArrayLayer);
        Assert.Equal(ResourceState.Undefined, fixture.Encoder.TextureBarriers[0].OldState);
    }

    /// Readable after write moves only what the PASS ACTUALLY WROTE, and only the part of it.
    [Fact]
    public void ReadableAfterWriteIsSubresourceAware()
    {
        using Fixture fixture = new Fixture();
        RenderGraphResource resource =
            fixture.AddResource("Cascades", fixture.MakeTexture(1, 4));
        resource.ReadableAfterWrite = true;
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = PassWith("Cascade1", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 1, 1)));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        fixture.Solver.EmitReadableAfterWriteBarriers(pass, fixture.Resources,
            fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(1u, fixture.Encoder.TextureBarriers[0].BaseArrayLayer);
        Assert.Equal(ResourceState.ShaderRead, fixture.Encoder.TextureBarriers[0].NewState);
    }

    /// A resource that did NOT ask to be readable is left where the pass put it.
    [Fact]
    public void WithoutTheRequestNothingIsMovedAfterAWrite()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("Color", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = PassWith("Write", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        fixture.Solver.EmitReadableAfterWriteBarriers(pass, fixture.Resources,
            fixture.Encoder);
        Assert.Empty(fixture.Encoder.TextureBarriers);
    }

    /// The final transition uses the state tracked against the TEXTURE, so it is right even when
    /// the resource was reached through another handle.
    [Fact]
    public void TheFinalTransitionComesFromTheTrackedState()
    {
        using Fixture fixture = new Fixture();
        TextureHandle backbuffer = fixture.MakeTexture();
        RenderGraphResource resource = fixture.AddResource("Backbuffer", backbuffer);
        resource.FinalState = ResourceState.Present;
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = PassWith("Draw", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        fixture.Solver.EmitFinalTransitions(fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(ResourceState.RenderTarget, fixture.Encoder.TextureBarriers[0].OldState);
        Assert.Equal(ResourceState.Present, fixture.Encoder.TextureBarriers[0].NewState);
    }

    /// A final transition over a resource whose subresources DISAGREE emits one barrier each,
    /// because each is coming from somewhere different.
    [Fact]
    public void ANonUniformFinalTransitionSplits()
    {
        using Fixture fixture = new Fixture();
        RenderGraphResource resource =
            fixture.AddResource("Cascades", fixture.MakeTexture(1, 2));
        resource.FinalState = ResourceState.ShaderRead;
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = PassWith("Cascade0", Access(0,
            RGAccessType.WriteDepthTarget, new RGSubresourceRange(0, 1, 0, 1)));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        fixture.Encoder.Clear();

        fixture.Solver.EmitFinalTransitions(fixture.Resources, fixture.Encoder);

        Assert.Equal(2, fixture.Encoder.TextureBarriers.Count);
        foreach (TextureBarrier barrier in fixture.Encoder.TextureBarriers)
        {
            Assert.Equal(ResourceState.ShaderRead, barrier.NewState);
        }
    }

    /// A TRANSIENT starts from undefined every frame, whatever state the pooled texture it was
    /// handed was left in by whoever had it last.
    [Fact]
    public void ATransientAlwaysStartsUndefined()
    {
        using Fixture fixture = new Fixture();
        TextureHandle texture = fixture.MakeTexture(1, 1);
        _ = fixture.AddResource("Scratch", texture, RGResourceLifetime.Transient);
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = PassWith("Write", Access(0, RGAccessType.WriteColorTarget));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);

        Assert.Single(fixture.Encoder.TextureBarriers);
        Assert.Equal(ResourceState.Undefined, fixture.Encoder.TextureBarriers[0].OldState);
        Assert.Equal(ResourceState.RenderTarget, fixture.Encoder.TextureBarriers[0].NewState);
    }

    /// A PERSISTENT resource resumes from what it ended the last frame in, including when its
    /// subresources disagreed.
    [Fact]
    public void APersistentResourceResumesItsSubresourceStates()
    {
        using Fixture fixture = new Fixture();
        TextureHandle texture = fixture.MakeTexture(1, 2);
        RenderGraphResource resource = fixture.AddResource("History", texture,
            RGResourceLifetime.Persistent);
        resource.PersistentData =
            new PersistentResource(texture, TextureViewHandle.Invalid);

        // The first frame writes one layer, so the two diverge.
        fixture.Solver.Reset(fixture.Resources);
        RenderGraphPass pass = PassWith("Write", Access(0, RGAccessType.WriteColorTarget,
            new RGSubresourceRange(0, 1, 0, 1)));
        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);
        fixture.Solver.UpdatePersistentStates(fixture.Resources);

        Assert.False(resource.PersistentData.FirstFrame);
        Assert.Equal(2, resource.PersistentData.SubresourceStates.Count);

        // The next frame resumes exactly that, so the written layer is not transitioned again.
        fixture.Encoder.Clear();
        fixture.Solver.Reset(fixture.Resources);
        RenderGraphPass again = PassWith("WriteAgain", Access(0,
            RGAccessType.WriteColorTarget, new RGSubresourceRange(0, 1, 0, 1)));
        fixture.Solver.EmitBarriers(again, fixture.Resources, fixture.Encoder);

        Assert.Empty(fixture.Encoder.TextureBarriers);
    }

    /// A buffer is tracked per handle rather than per subresource, and its barrier carries the
    /// buffer.
    [Fact]
    public void ABufferTransitionsAsAWhole()
    {
        using Fixture fixture = new Fixture();
        Diligent.RHI.BufferDesc bufferDesc = new Diligent.RHI.BufferDesc();
        bufferDesc.Label = "RGBarrierTests.ABufferTransitionsAsAWhole";
        bufferDesc.Size = 256;
        bufferDesc.Usage = BufferUsage.Storage;
        BufferHandle buffer = fixture.Device.CreateBuffer(bufferDesc).Value;
        try
        {
            RenderGraphResource resource = new RenderGraphResource("Counts",
                RGResourceType.Buffer, RGResourceLifetime.Imported);
            resource.Buffer = buffer;

            RenderGraphResource?[] resources = [resource];
            fixture.Solver.Reset(resources);

            RenderGraphPass pass = PassWith("Compute", Access(0, RGAccessType.WriteStorage));
            fixture.Solver.EmitBarriers(pass, resources, fixture.Encoder);

            Assert.Single(fixture.Encoder.BufferBarriers);
            Assert.Equal(buffer, fixture.Encoder.BufferBarriers[0].Buffer);
            Assert.Equal(ResourceState.ShaderWrite,
                fixture.Encoder.BufferBarriers[0].NewState);
        }
        finally
        {
            BufferHandle doomed = buffer;
            fixture.Device.DestroyBuffer(ref doomed);
        }
    }

    /// Several barriers from one emit point go out as ONE group: a barrier is a stall, and several
    /// groups where one would do stalls several times.
    [Fact]
    public void EverythingFromOneEmitPointIsOneGroup()
    {
        using Fixture fixture = new Fixture();
        _ = fixture.AddResource("A", fixture.MakeTexture());
        _ = fixture.AddResource("B", fixture.MakeTexture());
        fixture.Solver.Reset(fixture.Resources);

        RenderGraphPass pass = new RenderGraphPass("Both", RGPassType.Render);
        pass.Accesses.Add(Access(0, RGAccessType.WriteColorTarget));
        pass.Accesses.Add(Access(1, RGAccessType.ReadTexture));

        fixture.Solver.EmitBarriers(pass, fixture.Resources, fixture.Encoder);

        Assert.Equal(2, fixture.Encoder.TextureBarriers.Count);
        Assert.Equal(1, fixture.Encoder.GroupCount);
    }
}
