using System;

namespace Diligent.Core;

/// One unit of work queued on the pool.
///
/// A delegate already type-erases the callable, so the item is just the delegate and the counter
/// it signals; no hand-rolled void* plus invoke and destroy function pointers.
///
/// The Beef said the pool OWNED Work and deleted it once it had run. The collector owns it here,
/// so nothing frees a delegate and a pool that is destroyed with work still queued leaks nothing.
public readonly struct JobItem
{
    public JobItem(Action work, Counter? signal)
    {
        Work = work;
        Signal = signal;
    }

    public Action Work { get; }

    /// Decremented when the job completes; may be null.
    public Counter? Signal { get; }
}
