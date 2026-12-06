using System;
using Diligent.Core;

namespace Diligent.Resource;

/// One asynchronous load in flight.
///
/// Main-thread only.
internal sealed class PendingLoad
{
    public ResourceHandle Handle = null!;

    public Guid Id;

    /// The decode, ended once its result is queued. A synchronous bind of this identity waits on
    /// it, which a pool of no workers runs there.
    ///
    /// Beef took a reference on the handle and gave it back with the record; a C# TaskHandle is
    /// not counted (decision 14), so this is just the handle.
    public TaskHandle? Task;

    /// The product is set on the main thread; the record can be reaped once it is.
    public bool Finalized;

    /// Which load this is: a decode lands only on its own record.
    public ulong Serial;

    /// A reload built the product since: the decode is dropped.
    public bool Superseded;
}
