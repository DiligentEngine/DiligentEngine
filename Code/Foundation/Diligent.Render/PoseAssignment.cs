namespace Diligent.Render;

/// How a skinned instance picks its pose out of the shared palettes.
///
/// The Beef carried [Reflect] and [Scriptable] here, which the no-scripting decision retires: C#
/// reflection is not opt in, so there is nothing to annotate.
public enum PoseAssignment : byte
{
    /// Scattered, and decorrelated from any spatial layout: the natural default for a crowd of
    /// independent agents.
    Hashed,

    /// The instance's index modulo the palette count, which makes a phase gradient, though only
    /// where the instances are laid out in the order that gradient should follow.
    Sequential,

    /// The CALLER supplies a per instance index, for a layout aware look the renderer cannot work
    /// out from a flat index: columns, spatial clusters, or gameplay state.
    Explicit,

    /// Every instance on a clip at the same phase: a crowd that moves in step (dancers on a beat,
    /// a column marching).
    Unison,
}
