using System;
using System.Collections.Generic;

namespace Diligent.Resource;

/// A replaceable slot holding one runtime product.
///
/// Everything points at the HANDLE rather than at the product, so replacing the product is seen
/// by every holder at once. That is what makes hot reload work without telling anyone.
///
/// Owned by the manager's cache. Proxies observe it weakly, so a handle that goes away is
/// reported rather than leaving a stale pointer behind.
///
/// It remembers its product type so the manager can rebuild it without being told again.
///
/// This is where decision 14's deferred question comes due, and it is answered in three parts:
///
///  - The handle is IDisposable and DISPOSES its product. Beef's destructor deleted it, and the
///    timing is the point: a product owns GPU views and buffers, and the graveyard exists to
///    release them a known number of frames after nothing can be drawing with them. A collector
///    cannot promise that, so the release is explicit.
///  - It knows what holds it, and the answer has TWO halves, because its two kinds of holder
///    end differently. A stored proxy is retained and forgotten by its owner, which is a
///    balanced pair someone actually writes, so those are a count. A ResourceHold belongs to a
///    PRODUCT (a material holding the texture it draws with), and nothing disposes a product, so
///    those are watched WEAKLY and counted while they live. That is the call `StaticMeshLife`
///    already made for the mesh upload cache: a weak reference stops resolving once the owner is
///    collected, which is the whole question the cache asks. Beef read the same question off a
///    SharedObject's reference count, where the last share out released the handle; this reads
///    it off reachability, and a holder that is collected gives its hold back exactly as the
///    Beef's did. Either way the cache itself is not a holder, so "cache only" is zero here and
///    was one there.
///  - A DISPOSED handle reads as gone, which is what makes "a holder is told rather than
///    dangling" deterministic: the manager disposes its handles as it goes, and a proxy watching
///    one answers null at once rather than at the next collection.
public sealed class ResourceHandle : IDisposable
{
    /// Holds WATCHED rather than counted: a product's hold is given back by the collector when
    /// the product goes, since nothing disposes a product. Lazily made, because most handles
    /// never have one.
    private List<WeakReference<ResourceHold>>? m_watched;

    private object? m_product;
    private Action? m_onReady;

    /// The holders that announce themselves and give it back: a stored proxy.
    private int m_retained;

    /// The current product, or null. The handle owns it.
    public object? Product => m_product;

    public ulong ProductTypeId { get; private set; }

    public ResourceState State { get; private set; } = ResourceState.Unloaded;

    /// Whether the manager has let this handle go. A proxy reads a disposed handle as gone.
    public bool IsDisposed { get; private set; }

    /// How many stored holders are watching: a retained proxy, and every ResourceHold whose
    /// owner is still alive. The cache itself is not one of them.
    ///
    /// Reading this COMPACTS the watched list, dropping the holds whose owners have been
    /// collected. Main thread only, as Retain and Forget are: every hold in the engine is made
    /// on the thread that binds the resource.
    ///
    /// A CYCLE still pins both ends, as it did in the Beef: two products each holding the
    /// other's handle keep each other reachable, so neither hold ever clears. Nothing in the
    /// engine does that, and a reference count could not have answered it either.
    public int Holds => m_retained + LiveHolds();

    /// Fires ONCE, on the main thread, when an async load reaches Ready, and is then cleared.
    ///
    /// Set it before or during Pending. A load that is ALREADY ready fires nothing: the callback
    /// is for the transition, and a caller holding a ready handle can just look at it. Pass null
    /// to cancel.
    public void SetOnReady(Action? callback) => m_onReady = callback;

    /// Taken and cleared BEFORE it is called, so a callback that binds something (and so
    /// re-enters the manager) cannot see itself still armed and fire twice.
    internal void FireOnReady()
    {
        Action? callback = m_onReady;
        if (callback is null)
        {
            return;
        }

        m_onReady = null;
        callback();
    }

    /// A stored holder arrives and leaves. Balanced: a proxy that retains forgets.
    internal void Retain() => m_retained++;

    internal void Forget()
    {
        if (m_retained > 0)
        {
            m_retained--;
        }
    }

    /// A ResourceHold starts watching. Watched weakly, so the hold's owner being collected is
    /// what gives it back.
    internal void AddHold(ResourceHold hold)
    {
        m_watched ??= [];
        m_watched.Add(new WeakReference<ResourceHold>(hold));
    }

    /// A ResourceHold disposed: given back now rather than at the next collection.
    internal void RemoveHold(ResourceHold hold)
    {
        if (m_watched is null)
        {
            return;
        }

        for (int i = 0; i < m_watched.Count; i++)
        {
            if (!m_watched[i].TryGetTarget(out ResourceHold? watched))
            {
                continue;
            }

            if (ReferenceEquals(watched, hold))
            {
                m_watched.RemoveAt(i);
                return;
            }
        }
    }

    internal void SetProductTypeId(ulong productTypeId) => ProductTypeId = productTypeId;

    internal void SetState(ResourceState state) => State = state;

    /// Swaps the product, disposing the old one. Every holder sees the new one on its next look,
    /// which is the whole point of the indirection.
    internal void Replace(object? product)
    {
        if (ReferenceEquals(m_product, product))
        {
            return;
        }

        object? old = m_product;
        m_product = product;
        (old as IDisposable)?.Dispose();
    }

    /// Swaps the product WITHOUT disposing the old one, handing it back instead.
    ///
    /// A rebuild uses this so the outgoing product can be parked rather than released: a GPU
    /// product owns views and buffers that frames still in flight may reference, and releasing it
    /// the instant a hot reload lands is a use after free on the GPU side. The manager's
    /// graveyard holds it for a few frames.
    internal object? Detach(object? product)
    {
        if (ReferenceEquals(m_product, product))
        {
            return null;
        }

        object? old = m_product;
        m_product = product;
        return old;
    }

    /// The manager lets the handle go: its product is released and every proxy watching it reads
    /// null from here on.
    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;
        m_onReady = null;

        object? product = m_product;
        m_product = null;
        (product as IDisposable)?.Dispose();

        State = ResourceState.Unloaded;
    }

    /// The watched holds whose owners are still alive, compacting the dead ones out as it counts.
    private int LiveHolds()
    {
        if (m_watched is null)
        {
            return 0;
        }

        int live = 0;
        for (int i = m_watched.Count - 1; i >= 0; i--)
        {
            if (m_watched[i].TryGetTarget(out _))
            {
                live++;
            }
            else
            {
                m_watched.RemoveAt(i);
            }
        }

        return live;
    }
}
