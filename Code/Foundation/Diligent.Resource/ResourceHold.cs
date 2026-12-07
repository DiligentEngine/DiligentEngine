using System;

namespace Diligent.Resource;

/// Keeps a resource loaded for whatever holds this: a hold on the handle, given back when it is
/// disposed. For a holder that keeps a piece of a product rather than the product (a material
/// drawing with a texture's GPU view, which belongs to the texture) and cannot depend on the
/// resource library itself: it keeps the hold beside the piece.
///
/// Beef made this a SharedObject so several owners could share one hold and the last one out
/// released it. Here it has ONE owner, because that is what every call site does, and a second
/// owner holds a second hold: the count that mattered was the handle's, and the handle still has
/// it.
///
/// THE HANDLE WATCHES THIS WEAKLY, which is what replaces the Beef's last share out. A hold
/// belongs to a product, and nothing disposes a product: a material drawing with a texture's view
/// is let go by the game, collected, and its hold goes with it, at which point the handle stops
/// counting it and the texture can be purged. Disposing is still the way to give one back AT
/// ONCE, and a holder that knows when it is finished (a sequence runner released by its play)
/// should; one that does not need never.
public sealed class ResourceHold : IDisposable
{
    private readonly WeakReference<ResourceHandle>? m_handle;
    private ResourceHandle? m_held;

    /// Holds a handle (null holds nothing).
    public ResourceHold(ResourceHandle? handle)
    {
        if (handle is null)
        {
            return;
        }

        m_handle = new WeakReference<ResourceHandle>(handle);
        m_held = handle;
        handle.AddHold(this);
    }

    /// The handle it holds, or null.
    public ResourceHandle? Handle
    {
        get
        {
            if (m_handle is null || !m_handle.TryGetTarget(out ResourceHandle? handle))
            {
                return null;
            }

            return handle.IsDisposed ? null : handle;
        }
    }

    /// Puts a hold on a handle in a slot, letting go of the one there: what a holder does when
    /// what it reads changes.
    public static void Replace(ref ResourceHold? slot, ResourceHandle? handle)
    {
        ResourceHold held = new ResourceHold(handle);
        Drop(ref slot);
        slot = held;
    }

    /// Lets go of the hold in a slot, if any.
    public static void Drop(ref ResourceHold? slot)
    {
        slot?.Dispose();
        slot = null;
    }

    public void Dispose()
    {
        ResourceHandle? held = m_held;
        m_held = null;
        held?.RemoveHold(this);
    }
}
