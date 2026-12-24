using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// The name a HUMAN should see, where the identifier is not it.
///
/// `CastShadows` is the identity and is what serialisation and script both address; "Cast
/// Shadows" is what an inspector row is labelled. Absent, a reader derives one from the
/// identifier, so this is for the cases where deriving gets it wrong.
///
/// On types and members alike, and by far the most used of the reflection marks.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum
        | AttributeTargets.Interface | AttributeTargets.Field | AttributeTargets.Property
        | AttributeTargets.Method,
    Inherited = false,
    AllowMultiple = false)]
public sealed class DisplayNameAttribute : Attribute
{
    public DisplayNameAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
