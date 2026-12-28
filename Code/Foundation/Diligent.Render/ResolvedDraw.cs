using Diligent.RHI;

namespace Diligent.Render;

/// A FULLY RESOLVED draw: every piece of GPU state settled, ready to emit as pure commands.
///
/// This is the split that makes parallel command recording possible. Resolving allocates, uploads
/// and caches, and happens on one thread; emitting touches NO shared state, so it can run across
/// threads or into off thread bundles.
///
/// The bind groups follow the engine's set frequency convention, which every renderer keeps to: the
/// view per frame, the object per draw, then the material, then the light lists.
public struct ResolvedDraw
{
    public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;

    public BindGroupHandle ViewSet = BindGroupHandle.Invalid;
    public uint ViewOffset = 0;
    public bool ViewDynamic = false;

    public BindGroupHandle DrawSet = BindGroupHandle.Invalid;
    public uint DrawOffset = 0;
    public bool DrawDynamic = false;

    public BindGroupHandle MaterialSet = BindGroupHandle.Invalid;
    public BindGroupHandle ClusterSet = BindGroupHandle.Invalid;

    /// A built in depth like program's cut-out (GpuCutoutPush), pushed when nought or above.
    public float AlphaThreshold = -1.0f;

    public BufferHandle VertexBuffer0 = BufferHandle.Invalid;
    public ulong VertexOffset0 = 0;

    /// A second stream: the skinning stream when skinned, or a draw's own settings read at the
    /// instance rate. An instanced draw's per instance offsets are a storage buffer in its set
    /// one group, bound at DrawOffset, not a vertex stream.
    public BufferHandle VertexBuffer1 = BufferHandle.Invalid;
    public ulong VertexOffset1 = 0;

    public BufferHandle IndexBuffer = BufferHandle.Invalid;
    public ulong IndexOffset = 0;
    public IndexFormat IndexFormat = IndexFormat.UInt32;
    public uint IndexCount = 0;
    public uint InstanceCount = 1;

    public ResolvedDraw()
    {
    }
}
