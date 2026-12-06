using System;
using System.Collections.Generic;
using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// What the builder records onto a pass.
public class RGPassBuilderTests
{
    private static RGHandle Handle(uint index) => new RGHandle(index, 0);

    /// A pass and a builder over it, which is what a setup callback is handed.
    private static RenderGraphPass Build(RGPassType type, Action<PassBuilder> setup)
    {
        RenderGraphPass pass = new RenderGraphPass("Test", type);
        PassBuilder builder = new PassBuilder(pass);
        setup(builder);
        return pass;
    }

    [Fact]
    public void ReadingATextureAddsAnAccess()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.ReadTexture(Handle(1)));

        Assert.Single(pass.Accesses);
        Assert.Equal(RGAccessType.ReadTexture, pass.Accesses[0].Type);
        Assert.Equal(Handle(1), pass.Accesses[0].Handle);
        Assert.True(pass.Accesses[0].Subresource.IsAll,
            "the whole thing unless told otherwise");
    }

    [Fact]
    public void AReadCanNameASubresource()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.ReadTexture(Handle(1), new RGSubresourceRange(0, 1, 2, 1)));

        Assert.Equal(new RGSubresourceRange(0, 1, 2, 1), pass.Accesses[0].Subresource);
    }

    [Fact]
    public void AColorTargetIsBothAnAttachmentAndAnAccess()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetColorTarget(0, Handle(3), LoadOp.Clear, StoreOp.Store));

        Assert.Single(pass.ColorTargets);
        Assert.Equal(Handle(3), pass.ColorTargets[0].Handle);
        Assert.Single(pass.Accesses);
        Assert.Equal(RGAccessType.WriteColorTarget, pass.Accesses[0].Type);
    }

    /// Loading AND storing is a READ WRITE, which is what makes it a hazard with itself rather
    /// than a state that happens to already match.
    [Fact]
    public void LoadingAndStoringAColorTargetIsAReadWrite()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetColorTarget(0, Handle(3), LoadOp.Load, StoreOp.Store));

        Assert.Equal(RGAccessType.ReadWriteColorTarget, pass.Accesses[0].Type);
    }

    /// A slot beyond the end grows the list, so a pass can attach to slot two without attaching to
    /// nought and one first.
    [Fact]
    public void ALaterSlotGrowsTheAttachmentList()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetColorTarget(2, Handle(5), LoadOp.Clear, StoreOp.Store));

        Assert.Equal(3, pass.ColorTargets.Count);
        Assert.Equal(Handle(5), pass.ColorTargets[2].Handle);
        Assert.False(pass.ColorTargets[0].Handle.IsValid, "the empty slots stay empty");
    }

    [Fact]
    public void ADepthTargetIsBothAnAttachmentAndAnAccess()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetDepthTarget(Handle(4), LoadOp.Clear, StoreOp.Store, 0.0f));

        Assert.NotNull(pass.DepthTarget);
        Assert.Equal(Handle(4), pass.DepthTarget!.Value.Handle);
        Assert.Equal(0.0f, pass.DepthTarget.Value.DepthClearValue);
        Assert.Equal(RGAccessType.WriteDepthTarget, pass.Accesses[0].Type);
    }

    [Fact]
    public void TheStencilOpsDefaultToLeavingItAlone()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetDepthTarget(Handle(4)));

        Assert.Equal(LoadOp.DontCare, pass.DepthTarget!.Value.StencilLoadOp);
        Assert.Equal(StoreOp.DontCare, pass.DepthTarget.Value.StencilStoreOp);
        Assert.Equal(0u, pass.DepthTarget.Value.StencilClearValue);
    }

    [Fact]
    public void TheStencilOpsCanBeStated()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetDepthTarget(Handle(4), LoadOp.Clear, StoreOp.Store, 1.0f,
                default, LoadOp.Clear, StoreOp.Store, 7));

        RGDepthTarget depth = pass.DepthTarget!.Value;
        Assert.Equal(LoadOp.Clear, depth.StencilLoadOp);
        Assert.Equal(StoreOp.Store, depth.StencilStoreOp);
        Assert.Equal(7u, depth.StencilClearValue);
    }

    /// A depth attachment that DISCARDS is still a write.
    ///
    /// The access is what keeps the transient referenced and therefore allocated; without it the
    /// resource counts down to nothing, is never allocated, and the whole pass is dropped at the
    /// null attachment guard. A scratch stencil used only inside the pass is exactly this case.
    [Fact]
    public void ADiscardedDepthTargetIsStillAWrite()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetDepthTarget(Handle(4), LoadOp.Clear, StoreOp.DontCare));

        Assert.Single(pass.Accesses);
        Assert.Equal(RGAccessType.WriteDepthTarget, pass.Accesses[0].Type);
    }

    [Fact]
    public void ReadingDepthAttachesItReadOnly()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.ReadDepth(Handle(4)));

        Assert.True(pass.DepthTarget!.Value.ReadOnly);
        Assert.Equal(LoadOp.Load, pass.DepthTarget.Value.DepthLoadOp);
        Assert.Equal(RGAccessType.ReadDepthStencil, pass.Accesses[0].Type);
    }

    /// Sampling depth is a read with NO attachment, which is how a shadow map is read by a pass
    /// that is drawing somewhere else entirely.
    [Fact]
    public void SamplingDepthAttachesNothing()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SampleDepth(Handle(7)));

        Assert.Null(pass.DepthTarget);
        Assert.Single(pass.Accesses);
        Assert.Equal(RGAccessType.SampleDepthStencil, pass.Accesses[0].Type);
        Assert.True(pass.Accesses[0].IsRead && !pass.Accesses[0].IsWrite);
    }

    [Fact]
    public void SamplingDepthCanNameACascade()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SampleDepth(Handle(7), new RGSubresourceRange(0, 1, 2, 1)));

        Assert.Equal(new RGSubresourceRange(0, 1, 2, 1), pass.Accesses[0].Subresource);
    }

    [Fact]
    public void TheCullingFlagsAreRecorded()
    {
        RenderGraphPass neverCull = Build(RGPassType.Render, builder => builder.NeverCull());
        Assert.True(neverCull.NeverCull && neverCull.ShouldSurviveCulling);

        RenderGraphPass sideEffects =
            Build(RGPassType.Render, builder => builder.HasSideEffects());
        Assert.True(sideEffects.HasSideEffects && sideEffects.ShouldSurviveCulling);

        RenderGraphPass plain = Build(RGPassType.Render, builder => { });
        Assert.False(plain.ShouldSurviveCulling);
    }

    /// The condition is checked at EXECUTION time, so a pass can skip a frame without being
    /// rebuilt out of the graph.
    [Fact]
    public void AConditionIsStoredAndOwned()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.EnableIf(() => false));

        Assert.NotNull(pass.Condition);
        Assert.False(pass.Condition!());
    }

    [Fact]
    public void StorageAndCopyAccessesAreRecorded()
    {
        RenderGraphPass pass = Build(RGPassType.Compute, builder =>
        {
            _ = builder.WriteStorage(Handle(1));
            _ = builder.ReadWriteStorage(Handle(2));
            _ = builder.CopySrc(Handle(3));
            _ = builder.CopyDst(Handle(4));
        });

        Assert.Equal(4, pass.Accesses.Count);
        Assert.Equal(RGAccessType.WriteStorage, pass.Accesses[0].Type);
        Assert.Equal(RGAccessType.ReadWriteStorage, pass.Accesses[1].Type);
        Assert.Equal(RGAccessType.ReadCopySrc, pass.Accesses[2].Type);
        Assert.Equal(RGAccessType.WriteCopyDst, pass.Accesses[3].Type);
    }

    /// A resolve target rewrites the multisampled slot's store to a DISCARD, since its samples are
    /// not wanted once resolved, and registers the resolve as a write so the graph allocates it.
    [Fact]
    public void AResolveTargetDiscardsTheMultisampledSamples()
    {
        RenderGraphPass pass = Build(RGPassType.Render, builder =>
        {
            _ = builder.SetColorTarget(0, Handle(1), LoadOp.Clear, StoreOp.Store);
            _ = builder.SetResolveTarget(0, Handle(2));
        });

        Assert.Equal(StoreOp.DontCare, pass.ColorTargets[0].StoreOp);
        Assert.Equal(Handle(2), pass.ColorTargets[0].ResolveHandle);
        Assert.Equal(2, pass.Accesses.Count);
        Assert.Equal(Handle(2), pass.Accesses[1].Handle);
        Assert.Equal(RGAccessType.WriteColorTarget, pass.Accesses[1].Type);
    }

    /// Every method answers the builder, so a setup reads as one statement.
    [Fact]
    public void TheBuilderChains()
    {
        RenderGraphPass pass = Build(RGPassType.Render, builder =>
            _ = builder
                .ReadTexture(Handle(1))
                .SetColorTarget(0, Handle(2), LoadOp.Clear, StoreOp.Store)
                .SetDepthTarget(Handle(3))
                .NeverCull()
                .DependsOn(new PassHandle(5)));

        Assert.Equal(3, pass.Accesses.Count);
        Assert.Single(pass.ColorTargets);
        Assert.NotNull(pass.DepthTarget);
        Assert.True(pass.NeverCull);
        Assert.Equal(new PassHandle(5), pass.Dependencies[0]);
    }

    /// An attachment that LOADS is a read whether the pass declared one or not, which is what the
    /// compiler reasons about.
    [Fact]
    public void LoadingAnAttachmentFoldsIntoTheInputs()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetColorTarget(0, Handle(1), LoadOp.Load, StoreOp.Store));

        List<RGResourceAccess> inputs = [];
        pass.GetInputs(inputs);

        // Once as the declared read write, once folded in from the attachment.
        int readsOfOne = 0;
        foreach (RGResourceAccess input in inputs)
        {
            if (input.Handle == Handle(1))
            {
                readsOfOne++;
            }
        }

        Assert.True(readsOfOne >= 1);

        List<RGResourceAccess> outputs = [];
        pass.GetOutputs(outputs);
        int writesOfOne = 0;
        foreach (RGResourceAccess output in outputs)
        {
            if (output.Handle == Handle(1))
            {
                writesOfOne++;
            }
        }

        Assert.True(writesOfOne >= 1, "and storing it is a write");
    }

    /// A CLEARED attachment is not a read: nothing that was in it survives.
    [Fact]
    public void AClearedAttachmentIsNotARead()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetColorTarget(0, Handle(1), LoadOp.Clear, StoreOp.Store));

        List<RGResourceAccess> inputs = [];
        pass.GetInputs(inputs);
        Assert.Empty(inputs);
    }

    /// A read only depth attachment is an input even though it does not load, because it is bound
    /// and tested against.
    [Fact]
    public void AReadOnlyDepthAttachmentIsAnInput()
    {
        RenderGraphPass pass = Build(RGPassType.Render,
            builder => builder.SetReadOnlyDepthTarget(Handle(4)));

        List<RGResourceAccess> inputs = [];
        pass.GetInputs(inputs);
        Assert.NotEmpty(inputs);

        List<RGResourceAccess> outputs = [];
        pass.GetOutputs(outputs);
        Assert.Empty(outputs);
    }
}
