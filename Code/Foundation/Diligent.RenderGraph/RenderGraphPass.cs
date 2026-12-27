using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// One pass: what it touches, what it attaches, what it depends on, and the body it records.
///
/// The Beef's pass OWNED its callbacks and deleted them; a delegate here is the collector's, so
/// handing one over and forgetting it costs nothing to say.
public sealed class RenderGraphPass
{
    public RenderGraphPass(string name, RGPassType type)
    {
        Name = name;
        Type = type;
    }

    /// Makes this record a new pass, as a fresh one would be, keeping its lists' capacity: the
    /// graph keeps its pass records between frames rather than making them anew each frame.
    internal void Begin(string name, RGPassType type)
    {
        Name = name;
        Type = type;
        QueueType = QueueType.Graphics;
        Accesses.Clear();
        ColorTargets.Clear();
        DepthTarget = null;
        Dependencies.Clear();
        HasViewport = false;
        ViewportX = 0;
        ViewportY = 0;
        ViewportWidth = 0;
        ViewportHeight = 0;
        IsCulled = false;
        NeverCull = false;
        HasSideEffects = false;
        Condition = null;
        ExecutionOrder = -1;
        ExecuteCallback = null;
        BundleCallback = null;
        ComputeCallback = null;
        CopyCallback = null;
    }

    /// Lets go of what the frame's pass held (its callbacks capture the frame's state) while the
    /// record waits to be used again.
    internal void Release()
    {
        Condition = null;
        ExecuteCallback = null;
        BundleCallback = null;
        ComputeCallback = null;
        CopyCallback = null;
    }

    // ---- identity ----

    public string Name { get; set; }

    public RGPassType Type { get; set; }

    public QueueType QueueType { get; set; } = QueueType.Graphics;

    // ---- the declared work ----

    public List<RGResourceAccess> Accesses { get; } = [];

    public List<RGColorTarget> ColorTargets { get; } = [];

    public RGDepthTarget? DepthTarget { get; set; }

    public List<PassHandle> Dependencies { get; } = [];

    // ---- an optional viewport override, otherwise the whole attachment is used ----

    public bool HasViewport { get; set; }

    public int ViewportX { get; set; }

    public int ViewportY { get; set; }

    public uint ViewportWidth { get; set; }

    public uint ViewportHeight { get; set; }

    // ---- compile flags ----

    public bool IsCulled { get; set; }

    public bool NeverCull { get; set; }

    public bool HasSideEffects { get; set; }

    /// An optional condition checked at execution time, so a pass can skip itself for a frame
    /// without being rebuilt out of the graph.
    public Func<bool>? Condition { get; set; }

    /// Assigned by the topological sort.
    public int ExecutionOrder { get; set; } = -1;

    // ---- the body, one of which is set per pass type ----

    public Action<IRenderPassEncoder>? ExecuteCallback { get; set; }

    /// A render pass whose body is RECORDED BUNDLES rather than commands, which is what lets
    /// several threads record one pass.
    public Action<ICommandEncoder, List<IRenderBundle>>? BundleCallback { get; set; }

    public Action<IComputePassEncoder>? ComputeCallback { get; set; }

    public Action<ICommandEncoder>? CopyCallback { get; set; }

    /// Whether culling must keep this pass whatever the graph thinks of its outputs.
    public bool ShouldSurviveCulling => NeverCull || HasSideEffects;

    /// What this pass READS: its declared reads, plus every attachment it loads.
    ///
    /// An attachment that loads is a read whether the pass said so or not, and the compiler
    /// reasons about accesses rather than about attachments.
    public void GetInputs(List<RGResourceAccess> outAccesses)
    {
        ArgumentNullException.ThrowIfNull(outAccesses);

        foreach (RGResourceAccess access in Accesses)
        {
            if (access.IsRead)
            {
                outAccesses.Add(access);
            }
        }

        foreach (RGColorTarget target in ColorTargets)
        {
            if (target.LoadOp == LoadOp.Load)
            {
                outAccesses.Add(new RGResourceAccess(target.Handle, RGAccessType.ReadTexture,
                    target.Subresource));
            }
        }

        if (DepthTarget != null)
        {
            RGDepthTarget depth = DepthTarget.Value;

            // Read only depth is a read even when it does not load: it is bound as an attachment
            // and sampled.
            if ((depth.DepthLoadOp == LoadOp.Load) || depth.ReadOnly)
            {
                outAccesses.Add(new RGResourceAccess(depth.Handle,
                    RGAccessType.ReadDepthStencil, depth.Subresource));
            }
        }
    }

    /// What this pass WRITES: its declared writes, plus every attachment it stores.
    public void GetOutputs(List<RGResourceAccess> outAccesses)
    {
        ArgumentNullException.ThrowIfNull(outAccesses);

        foreach (RGResourceAccess access in Accesses)
        {
            if (access.IsWrite)
            {
                outAccesses.Add(access);
            }
        }

        foreach (RGColorTarget target in ColorTargets)
        {
            if (target.StoreOp == StoreOp.Store)
            {
                outAccesses.Add(new RGResourceAccess(target.Handle,
                    RGAccessType.WriteColorTarget, target.Subresource));
            }
        }

        if (DepthTarget != null)
        {
            RGDepthTarget depth = DepthTarget.Value;
            if ((depth.DepthStoreOp == StoreOp.Store) && !depth.ReadOnly)
            {
                outAccesses.Add(new RGResourceAccess(depth.Handle,
                    RGAccessType.WriteDepthTarget, depth.Subresource));
            }
        }
    }
}
