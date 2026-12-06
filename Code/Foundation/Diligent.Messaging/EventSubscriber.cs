using System;
using Diligent.Core;

namespace Diligent.Messaging;

/// One live subscription: which event, its handle, and what to call.
internal struct EventSubscriber
{
    public StringHash Name;
    public uint Handle;

    /// The Beef said BORROWED here, and that the subscriber owned the delegate and had to keep
    /// it alive until it unsubscribed. Nothing of the kind is needed now: this field is a
    /// reference, so the bus holding it IS what keeps the callback alive, and a subscriber that
    /// forgets its own copy changes nothing.
    public Action<object?> Callback;

    /// Unsubscribed during a drain: it hears nothing more and leaves the list between events.
    public bool Dead;

    public EventSubscriber(StringHash name, uint handle, Action<object?> callback)
    {
        Name = name;
        Handle = handle;
        Callback = callback;
        Dead = false;
    }
}
