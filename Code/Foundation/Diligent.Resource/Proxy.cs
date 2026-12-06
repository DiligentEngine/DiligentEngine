using System;

namespace Diligent.Resource;

/// A typed view of a resource handle.
///
/// Free to copy and free to store, because it observes the handle WEAKLY: the manager's cache
/// owns the handle. It follows the handle rather than the product, so it always sees whatever the
/// current product is, and it reports null rather than a stale pointer if the handle is gone.
///
/// A proxy that is STORED, one that outlives the call that made it, calls Retain and gives it
/// back with Forget. A local copy needs neither.
///
/// Retain does two things here where Beef's did one. It tells the HANDLE that something is
/// holding it, which is what Purge and the unused sweep ask; and it takes a strong reference, so
/// the handle cannot be collected while a stored proxy watches it. A handle the manager has
/// disposed still reads as gone, retained or not, which is what keeps "a holder is told rather
/// than dangling" true at the moment the manager goes rather than at the next collection.
public struct Proxy<T>
    where T : class
{
    private readonly WeakReference<ResourceHandle>? m_weak;

    /// Set only while retained: what keeps the handle alive for a stored proxy.
    private ResourceHandle? m_strong;

    public Proxy(ResourceHandle? handle) =>
        m_weak = handle is not null ? new WeakReference<ResourceHandle>(handle) : null;

    public bool IsNull => Handle is null;

    /// The handle, or null if it is gone or the manager has let it go.
    public ResourceHandle? Handle
    {
        get
        {
            if (m_weak is null || !m_weak.TryGetTarget(out ResourceHandle? handle))
            {
                return null;
            }

            return handle.IsDisposed ? null : handle;
        }
    }

    /// The product, or null if there is none yet, the build failed, or the handle is gone.
    public T? Get => Handle?.Product as T;

    public ResourceState State => Handle?.State ?? ResourceState.Unloaded;

    public void Retain()
    {
        ResourceHandle? handle = Handle;
        if (handle is null)
        {
            return;
        }

        handle.Retain();
        m_strong = handle;
    }

    public void Forget()
    {
        ResourceHandle? handle = m_strong;
        m_strong = null;

        // Through the strong reference rather than Handle: a disposed handle still has to have
        // its hold given back, or a purge that disposed it leaves the count wrong for a handle
        // that is revived under the same identity.
        handle?.Forget();
    }
}
