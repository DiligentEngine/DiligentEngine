using System;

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
///  - It carries its own HOLD count, which Retain and Forget move. Beef read "does anything
///    outside the cache hold this?" off its weak reference count, and that question has no
///    answer under a collector: Purge, the unused sweep and the Unreferenced column all need it,
///    so the one type that needs a count has one. It counts holders ALONE, where the Beef's
///    control block counted the cache as one, so "cache only" is zero here and was one there.
///  - A DISPOSED handle reads as gone, which is what makes "a holder is told rather than
///    dangling" deterministic: the manager disposes its handles as it goes, and a proxy watching
///    one answers null at once rather than at the next collection.
public sealed class ResourceHandle : IDisposable
{
    private object? m_product;
    private Action? m_onReady;
    private int m_holds;

    /// The current product, or null. The handle owns it.
    public object? Product => m_product;

    public ulong ProductTypeId { get; private set; }

    public ResourceState State { get; private set; } = ResourceState.Unloaded;

    /// Whether the manager has let this handle go. A proxy reads a disposed handle as gone.
    public bool IsDisposed { get; private set; }

    /// How many stored holders are watching: a retained proxy, a ResourceHold. The cache itself
    /// is not one of them.
    public int Holds => m_holds;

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
    internal void Retain() => m_holds++;

    internal void Forget()
    {
        if (m_holds > 0)
        {
            m_holds--;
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
}
