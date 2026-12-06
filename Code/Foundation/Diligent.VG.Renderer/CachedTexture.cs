using System.Collections.Generic;
using Diligent.Imaging;
using Diligent.RHI;

namespace Diligent.VG.Renderer;

/// One source image's GPU side.
public sealed class CachedTexture
{
    /// The identity key. NEVER dereferenced by the cache's own bookkeeping: by the time a batch
    /// names an evicted source, the object may already be collected.
    public ImageData? Source;

    /// The source's instance id, which is what guards against ADDRESS REUSE: a collected image and
    /// a new one the GC put at the same address are the same reference and different ids.
    public ulong SourceId;

    public TextureHandle GpuTexture;
    public TextureViewHandle View;

    /// Per frame and per spread, indexed as frame times the spread count plus the spread. The
    /// spread picks the sampler, and the sampler lives in the bind group.
    public List<BindGroupHandle> BindGroups { get; } = [];

    /// The view is CALLER OWNED, such as a viewport's render target, and is never destroyed here.
    public bool External;
}
