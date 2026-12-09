namespace Diligent.GUI;

/// One entry of `transition`: a property (or `all`), a duration, an easing, a delay.
public partial class TransitionSpec
{
}

public enum AnimationDirection : byte
{
    Normal,
    Reverse,
    Alternate,
    AlternateReverse,
}

public enum AnimationFill : byte
{
    None,
    Forwards,
    Backwards,
    Both,
}

/// One entry of `animation`.
public partial class AnimationSpec
{
}

/// What Motion.bf keeps out of the public surface: the longhands' text.
internal static partial class MotionDetail
{
}
