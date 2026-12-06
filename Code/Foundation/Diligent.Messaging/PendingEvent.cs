using Diligent.Core;

namespace Diligent.Messaging;

/// A published event waiting for the next drain.
///
/// The Beef's version was `IDisposable`, because its payload was a `Variant` the queue OWNED and
/// had to free once delivered. A payload is an object here and the collector owns it, so there is
/// nothing to dispose and nothing for a dropped queue to leak: clearing the list is the whole of
/// it. See the divergence table.
internal readonly struct PendingEvent
{
    public readonly StringHash Name;
    public readonly object? Payload;

    public PendingEvent(StringHash name, object? payload)
    {
        Name = name;
        Payload = payload;
    }
}
