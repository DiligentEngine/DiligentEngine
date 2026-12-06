using System;

namespace Diligent.Resource;

/// A decode that finished on a worker and is waiting for the main thread.
internal struct CompletedDecode
{
    public Guid Id;

    /// Its PendingLoad's.
    public ulong Serial;

    public ResourceHandle Handle;

    public IResourceFactory Factory;

    /// Null when the decode failed. The finalize takes it.
    public object? Decoded;
}
