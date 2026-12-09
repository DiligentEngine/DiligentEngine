using System;
using System.Collections.Generic;

namespace Diligent.GUI;

/// Deferred operations drained at a safe sync point (in GUIContext.Update, after the actions and
/// the bindings). This is how tree edits made mid-traversal (notably Node.Close) are applied
/// without mutating the tree while it is being walked: eepp's SceneRoot close-queue role,
/// generalized to arbitrary deferred operations.
///
/// One divergence. The Beef's Enqueue took OWNERSHIP of the delegate and Drain deleted each one
/// after running it, because a Beef delegate is an allocation the holder must free. Here the
/// collector retires them, so the queue holds the operations and nothing else: the third site in
/// this port to drop an explicit ownership transfer and need nothing in its place.
public sealed class MutationQueue
{
    private readonly List<Action> m_ops = [];

    public bool IsEmpty => m_ops.Count == 0;

    public void Enqueue(Action op)
    {
        ArgumentNullException.ThrowIfNull(op);
        m_ops.Add(op);
    }

    /// Runs and clears every queued operation. One enqueued during draining runs on the next
    /// drain.
    public void Drain()
    {
        // The batch is taken before anything runs, so an operation that enqueues another does not
        // extend the walk it is in the middle of.
        Action[] batch = [.. m_ops];
        m_ops.Clear();
        foreach (Action op in batch)
        {
            op();
        }
    }
}
