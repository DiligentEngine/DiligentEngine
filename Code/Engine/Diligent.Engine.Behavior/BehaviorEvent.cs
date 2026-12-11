using Diligent.Behavior;

namespace Diligent.Engine.Behavior;

/// What an emit puts on a scene's or a run's event bus: the event's name, so a subscriber
/// dispatching by name knows which one arrived, and its value.
///
/// PUBLIC, and not the behaviour system's own, because BOTH tiers publish it: a scene's behaviours
/// emit through the system, and a run emits on the run bus that every one of its scenes shares, so
/// a run level event has to arrive at a behaviour as the same shape a scene level one does. The
/// Beef had the two agree through `ScriptPayloads.ValueOf` over a `Variant`; one payload type
/// carrying its own name is the same information with nothing to keep in step.
public readonly struct BehaviorEvent
{
    public BehaviorEvent(string name, BehaviorValue payload)
    {
        Name = name;
        Payload = payload;
    }

    public string Name { get; }

    public BehaviorValue Payload { get; }
}
