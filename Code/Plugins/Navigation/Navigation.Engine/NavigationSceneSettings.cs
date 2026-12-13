using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Navigation;

/// The per scene navigation settings, which is what the debug overlay is gated on.
///
/// Both overlays work in an editor AND in a player, following the physics debugging
/// precedent: gated here, drawn by the runtime subsystem.
///
/// A CLASS where the Beef had a struct, by decision 32: the settings seam hands the block over as
/// an object, and a property write goes into the live one. [Reflect] rather than the Beef's
/// `[Reflect(.Type | .NonStaticFields)]`, the generated catalog describing every public member of
/// a reflected type.
[Reflect]
[DisplayName("Navigation")]
[Category("Navigation")]
public sealed class NavigationSceneSettings : ISerializable
{
    /// Draws the LOADED navmesh surface, which is what agents actually path on.
    public bool DebugDraw;

    /// Adds each agent's target line and its crowd state.
    public bool DebugDrawPaths;

    /// The last bake's intermediate data, the walkable spans and the region contours: HOW the
    /// bake arrived at the mesh. Cleared per bake; the live mesh above stays the ground truth
    /// for what a query sees.
    public bool DebugDrawBakeStages;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "debugDraw", ref DebugDraw);
        SerializeValue(ar, "debugDrawPaths", ref DebugDrawPaths);
        SerializeValue(ar, "debugDrawBakeStages", ref DebugDrawBakeStages);
    }
}
