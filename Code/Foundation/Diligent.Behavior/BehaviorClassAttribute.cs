using System;

namespace Diligent.Behavior;

/// A string field that names a behaviour class by its full type name, of `Kind`: what an editor
/// offers as a pick of the game's classes of that kind rather than as text.
[AttributeUsage(AttributeTargets.Field)]
public sealed class BehaviorClassAttribute : Attribute
{
    public BehaviorClassAttribute(BehaviorKind kind) => Kind = kind;

    public BehaviorKind Kind { get; }
}
