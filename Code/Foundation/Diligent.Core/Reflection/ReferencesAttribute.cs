using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// What a Guid member is the id of: the type a reference to it would point at (a collision
/// shape's source mesh names what a mesh cooks to), so an editor's slot offers what can fill it.
///
/// Only a plain Guid needs it, or a list of them (its elements' target): a Ref&lt;T&gt; says its
/// T itself.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property,
    Inherited = false,
    AllowMultiple = false)]
public sealed class ReferencesAttribute : Attribute
{
    /// Naming the type keeps it rooted for the trimmer: an editor reads this to offer what can
    /// fill a slot, so the type has to still be there to be offered.
    public ReferencesAttribute(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type target)
    {
        Target = target;
        TargetName = string.Empty;
    }

    /// The target's full name, for a library that cannot see the type it points at (a particle
    /// system's texture names its device's texture type); empty when <see cref="Target"/> says it.
    public ReferencesAttribute(string targetName)
    {
        Target = null;
        TargetName = targetName;
    }

    public Type? Target { get; }

    public string TargetName { get; }
}
