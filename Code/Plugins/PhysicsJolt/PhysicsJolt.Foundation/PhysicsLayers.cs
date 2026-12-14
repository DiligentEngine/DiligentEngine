namespace Diligent.Physics;

/// How a semantic layer and a designer group are folded into ONE backend layer.
///
/// The encoding is DENSE, semantic times the group count plus the group, because the backend's
/// pair filter is a table indexed by layer rather than a function: a sparse encoding would be a
/// table of mostly nothing.
///
/// The rules are the semantic ones first and the group matrix second, and a pair has to pass
/// both.
internal static class PhysicsLayers
{
    public const uint GroupCount = 32;

    /// A character's inner body: not a layer a body is authored on. Queries and moving bodies
    /// meet it; statics, triggers and other characters do not (the character itself stands on
    /// statics, senses triggers and meets other characters directly).
    public const PhysicsLayer Character = (PhysicsLayer)PhysicsLayerCount.Count;

    /// The four authored semantics and the character's, times thirty two groups.
    public const uint Count = (uint)(PhysicsLayerCount.Count + 1) * GroupCount;

    public const uint BroadPhaseStatic = 0;
    public const uint BroadPhaseMoving = 1;
    public const uint BroadPhaseCount = 2;

    public static uint From(PhysicsLayer layer, byte group)
        => ((uint)layer * GroupCount) + (group & (GroupCount - 1));

    public static PhysicsLayer Semantic(uint layer) => (PhysicsLayer)(layer / GroupCount);

    public static uint Group(uint layer) => layer % GroupCount;

    /// The semantic rules: two statics never pair, since neither can move into the other; a
    /// trigger senses only what MOVES, so neither another trigger nor a static; everything else
    /// collides.
    public static bool SemanticCollides(PhysicsLayer a, PhysicsLayer b)
    {
        if ((a == Character) || (b == Character))
        {
            PhysicsLayer other = (a == Character) ? b : a;
            return (other != PhysicsLayer.Static) && (other != PhysicsLayer.Trigger)
                && (other != Character);
        }

        if ((a == PhysicsLayer.Static) && (b == PhysicsLayer.Static))
        {
            return false;
        }

        if ((a == PhysicsLayer.Trigger) && (b == PhysicsLayer.Trigger))
        {
            return false;
        }

        if (((a == PhysicsLayer.Trigger) && (b == PhysicsLayer.Static))
            || ((a == PhysicsLayer.Static) && (b == PhysicsLayer.Trigger)))
        {
            return false;
        }

        return true;
    }
}
