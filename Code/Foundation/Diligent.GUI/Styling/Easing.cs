namespace Diligent.GUI;

public enum EasingKind : byte
{
    Linear,
    CubicBezier,
    Steps,
    /// One of the named curves past CSS's: a family eased in, out, or both.
    Named,
}

/// The named curves' families (easings.net's, as Godot's Tween and Zero's eases name them):
/// powers of t, a sine, an exponential, a circle, and three that leave [0, 1] on the way (back
/// overshoots, elastic rings, bounce bounces at the end).
public enum EaseFamily : byte
{
    Sine,
    Quad,
    Cubic,
    Quart,
    Quint,
    Expo,
    Circ,
    Back,
    Elastic,
    Bounce,
}

/// Which end of a family's curve is slow: the start (in), the end (out), or both (in-out).
public enum EaseMode : byte
{
    In,
    Out,
    InOut,
}

/// Where a steps() easing jumps: at the start of each interval, at its end, at both, or at
/// neither (CSS's jump-start, jump-end, jump-both, jump-none; start and end alias the first two).
public enum StepPosition : byte
{
    JumpStart,
    JumpEnd,
    JumpNone,
    JumpBoth,
}

public partial struct Easing
{
}

/// What Easing.bf keeps out of the public surface: the named curves' words.
internal static partial class EasingDetail
{
}
