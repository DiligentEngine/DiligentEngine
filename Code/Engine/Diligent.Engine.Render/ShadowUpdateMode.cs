namespace Diligent.Engine.Render;

/// How often a local light's shadow is re-rendered.
public enum ShadowUpdateMode : uint
{
    /// Re-rendered every frame.
    Realtime = 0,

    /// Rendered into the cached atlas layer, and redrawn when the LIGHT moves or changes, and
    /// where a caster moves, appears or goes (a figure walking, a door swinging) within its
    /// reach. Cheap for scenes that mostly stand still.
    Static = 1,
}
