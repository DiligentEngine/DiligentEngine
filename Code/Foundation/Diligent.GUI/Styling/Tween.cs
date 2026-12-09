namespace Diligent.GUI;

public partial class Tween
{
    private enum Route : byte
    {
        Unbound,
        Style,
        Reflected,
        /// A data model's value.
        Data,
    }
}

/// What Tween.bf keeps out of the public surface.
internal static partial class TweenDetail
{
}

/// A step of a group that waits.
public partial class TweenWait
{
}

/// A step of a group that calls back, taking no time.
public partial class TweenCall
{
}

public abstract partial class TweenGroup
{
}

public partial class TweenSequence
{
}

public partial class TweenParallel
{
}
