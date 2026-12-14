namespace Diligent.Engine.Physics;

/// The entity events physics posts to its scene (Scene.PostEntityEvent), one to each side of a
/// contact, which an entity's behaviors hear as on&lt;Name&gt;. A collision's arguments are the
/// other entity, the point, the normal and the speed (a float); a trigger's, the other entity
/// alone. The other entity is unassigned when its body no longer maps to a live entity (an end
/// after the body was destroyed).
public static class PhysicsEntityEvents
{
    public const string ContactBegin = "contactBegin";

    public const string ContactEnd = "contactEnd";

    public const string TriggerEnter = "triggerEnter";

    public const string TriggerExit = "triggerExit";
}
