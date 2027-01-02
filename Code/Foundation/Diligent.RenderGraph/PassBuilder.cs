namespace Diligent.RenderGraph;

using System;
using System.Collections.Generic;
using Diligent.RHI;

/// The fluent builder a pass's setup is handed, to declare what it reads, what it writes, what it
/// attaches, and what it records.
///
/// Every method answers the builder, so a setup reads as one statement. The pass is BORROWED: the
/// graph owns it, and a builder lives only for the setup call.
///
/// The subresource parameters default to `default` where the Beef said `.()`. A C# default
/// argument has to be a constant, and for this struct the two are the same value: every field's
/// initialiser is nought, which is what RGSubresourceRange.All means.
public sealed class PassBuilder
{
    private RenderGraphPass m_pass;

    public PassBuilder(RenderGraphPass pass)
    {
        ArgumentNullException.ThrowIfNull(pass);
        m_pass = pass;
    }

    /// Points this builder at another pass: the graph keeps one builder for every pass it adds.
    internal void Bind(RenderGraphPass pass) => m_pass = pass;

    // ---- reads ----

    public PassBuilder ReadTexture(RGHandle handle, RGSubresourceRange subresource = default)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadTexture, subresource));
        return this;
    }

    /// Samples a DEPTH texture in this pass's shader, a shadow map being the obvious one.
    ///
    /// A read and a barrier like any texture read, NOT a depth attachment, but the layout it
    /// transitions to is the depth read one a depth sampler demands rather than the ordinary
    /// shader read.
    public PassBuilder SampleDepth(RGHandle handle, RGSubresourceRange subresource = default)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.SampleDepthStencil,
            subresource));
        return this;
    }

    /// Attaches depth READ ONLY: the pass tests against it and does not write it, which is what
    /// lets the same texture be sampled while it is attached.
    public PassBuilder ReadDepth(RGHandle handle, RGSubresourceRange subresource = default)
    {
        RGDepthTarget target = new RGDepthTarget();
        target.Handle = handle;
        target.DepthLoadOp = LoadOp.Load;
        target.DepthStoreOp = StoreOp.Store;
        target.ReadOnly = true;
        target.Subresource = subresource;
        m_pass.DepthTarget = target;

        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadDepthStencil,
            subresource));
        return this;
    }

    public PassBuilder ReadBuffer(RGHandle handle)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadBuffer,
            RGSubresourceRange.All));
        return this;
    }

    // ---- render targets ----

    /// clearValue is NULLABLE where the Beef defaulted it to `.Black`. A C# default argument has
    /// to be a constant, and `default(ClearColor)` is not Black: the struct's A initialises to 1,
    /// which only `new` runs, so a zeroed one would clear to transparent instead of opaque black.
    ///
    /// <paramref name="alternateView"/> draws through the texture's sRGB or UNORM twin view
    /// (RenderGraph.HasAlternateView says whether it has one): the same bytes, encoded or not on
    /// the way in, so a pass can blend the values a target stores rather than linear ones.
    public PassBuilder SetColorTarget(int slot, RGHandle handle, LoadOp loadOp = LoadOp.Clear,
        StoreOp storeOp = StoreOp.Store, ClearColor? clearValue = null,
        RGSubresourceRange subresource = default, bool alternateView = false)
    {
        RGColorTarget target = new RGColorTarget();
        target.Handle = handle;
        target.AlternateView = alternateView;
        target.LoadOp = loadOp;
        target.StoreOp = storeOp;
        target.ClearValue = clearValue ?? ClearColor.Black;
        target.Subresource = subresource;

        while (m_pass.ColorTargets.Count <= slot)
        {
            m_pass.ColorTargets.Add(new RGColorTarget());
        }

        m_pass.ColorTargets[slot] = target;

        // Loading AND storing is a read write, which the barrier solver treats as a hazard with
        // itself rather than a state that happens to already match.
        if ((loadOp == LoadOp.Load) && (storeOp == StoreOp.Store))
        {
            m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadWriteColorTarget,
                subresource));
        }
        else if (storeOp == StoreOp.Store)
        {
            m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.WriteColorTarget,
                subresource));
        }

        return this;
    }

    /// The hardware MSAA resolve for a colour slot: the slot's multisampled target resolves into a
    /// single sampled one as the pass ends.
    ///
    /// The multisampled target's store becomes a DISCARD, since its samples are not wanted once
    /// resolved, and the resolve target is registered as a write so the graph allocates and
    /// transitions it. Called AFTER the slot's colour target, whose store it rewrites.
    public PassBuilder SetResolveTarget(int slot, RGHandle resolveHandle,
        RGSubresourceRange subresource = default)
    {
        while (m_pass.ColorTargets.Count <= slot)
        {
            m_pass.ColorTargets.Add(new RGColorTarget());
        }

        RGColorTarget target = m_pass.ColorTargets[slot];
        target.ResolveHandle = resolveHandle;
        target.StoreOp = StoreOp.DontCare;
        m_pass.ColorTargets[slot] = target;

        m_pass.Accesses.Add(new RGResourceAccess(resolveHandle, RGAccessType.WriteColorTarget,
            subresource));
        return this;
    }

    public PassBuilder SetDepthTarget(RGHandle handle, LoadOp loadOp = LoadOp.Clear,
        StoreOp storeOp = StoreOp.Store, float clearDepth = Depth.ClearValue,
        RGSubresourceRange subresource = default, LoadOp stencilLoadOp = LoadOp.DontCare,
        StoreOp stencilStoreOp = StoreOp.DontCare, uint clearStencil = 0)
    {
        RGDepthTarget target = new RGDepthTarget();
        target.Handle = handle;
        target.DepthLoadOp = loadOp;
        target.DepthStoreOp = storeOp;
        target.DepthClearValue = clearDepth;
        target.ReadOnly = false;
        target.StencilLoadOp = stencilLoadOp;
        target.StencilStoreOp = stencilStoreOp;
        target.StencilClearValue = clearStencil;
        target.Subresource = subresource;
        m_pass.DepthTarget = target;

        if ((loadOp == LoadOp.Load) && (storeOp == StoreOp.Store))
        {
            m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadWriteDepthTarget,
                subresource));
            return this;
        }

        // ANY depth attachment that is not read only is a write, INCLUDING one that discards: a
        // scratch depth or stencil used only within the pass is still written. The access is what
        // keeps the transient referenced and therefore allocated, and what drives its transition;
        // without it the resource counts down to nothing, is never allocated, and the pass is
        // dropped at the null attachment guard.
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.WriteDepthTarget,
            subresource));
        return this;
    }

    /// Depth tested but not written, which transitions to the depth read layout.
    public PassBuilder SetReadOnlyDepthTarget(RGHandle handle,
        RGSubresourceRange subresource = default)
    {
        RGDepthTarget target = new RGDepthTarget();
        target.Handle = handle;
        target.DepthLoadOp = LoadOp.Load;
        target.DepthStoreOp = StoreOp.Store;
        target.DepthClearValue = Depth.ClearValue;
        target.ReadOnly = true;
        target.Subresource = subresource;
        m_pass.DepthTarget = target;

        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadDepthStencil,
            subresource));
        return this;
    }

    // ---- storage ----

    public PassBuilder WriteStorage(RGHandle handle, RGSubresourceRange subresource = default)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.WriteStorage, subresource));
        return this;
    }

    public PassBuilder ReadWriteStorage(RGHandle handle, RGSubresourceRange subresource = default)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadWriteStorage,
            subresource));
        return this;
    }

    // ---- copies ----

    public PassBuilder CopySrc(RGHandle handle)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.ReadCopySrc,
            RGSubresourceRange.All));
        return this;
    }

    public PassBuilder CopyDst(RGHandle handle)
    {
        m_pass.Accesses.Add(new RGResourceAccess(handle, RGAccessType.WriteCopyDst,
            RGSubresourceRange.All));
        return this;
    }

    // ---- dependencies and flags ----

    /// An EXPLICIT dependency, for an ordering the declared accesses do not already imply.
    public PassBuilder DependsOn(PassHandle pass)
    {
        m_pass.Dependencies.Add(pass);
        return this;
    }

    /// Overrides the pass's viewport and scissor with a sub rectangle of the attachment, which is
    /// what a split screen needs. Without it a pass covers the whole attachment.
    public PassBuilder SetViewport(int x, int y, uint width, uint height)
    {
        m_pass.HasViewport = true;
        m_pass.ViewportX = x;
        m_pass.ViewportY = y;
        m_pass.ViewportWidth = width;
        m_pass.ViewportHeight = height;
        return this;
    }

    /// Keeps the pass even when nothing reads what it wrote.
    public PassBuilder NeverCull()
    {
        m_pass.NeverCull = true;
        return this;
    }

    /// Says the pass does something the graph cannot see, so culling must keep it.
    public PassBuilder HasSideEffects()
    {
        m_pass.HasSideEffects = true;
        return this;
    }

    /// A condition checked at execution time.
    public PassBuilder EnableIf(Func<bool> condition)
    {
        m_pass.Condition = condition;
        return this;
    }

    // ---- the body ----

    public PassBuilder SetExecute(Action<IRenderPassEncoder> callback)
    {
        m_pass.ExecuteCallback = callback;
        return this;
    }

    /// A render pass whose body is RECORDED BUNDLES, which is what lets several threads record one
    /// pass. The graph begins the pass expecting secondary buffers and replays the bundles in the
    /// order the callback filled them in.
    public PassBuilder SetBundleExecute(Action<ICommandEncoder, List<IRenderBundle>> callback)
    {
        m_pass.BundleCallback = callback;
        return this;
    }

    public PassBuilder SetComputeExecute(Action<IComputePassEncoder> callback)
    {
        m_pass.ComputeCallback = callback;
        return this;
    }

    public PassBuilder SetCopyExecute(Action<ICommandEncoder> callback)
    {
        m_pass.CopyCallback = callback;
        return this;
    }
}
