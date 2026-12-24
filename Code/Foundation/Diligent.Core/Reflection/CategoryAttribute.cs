using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// The group this belongs under, for a reader that presents many things at once.
///
/// On a TYPE it is the bucket a creation menu files it in. On a MEMBER it is the section an
/// inspector groups it into, which is how a component with thirty fields stays legible.
///
/// Grouping is the READER's job, not the author's: members carrying the same category need not be
/// adjacent, and a reader that cares should gather them. An older engine grouped only adjacent
/// fields and said so; that is a limitation to not repeat.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum
        | AttributeTargets.Interface | AttributeTargets.Field | AttributeTargets.Property
        | AttributeTargets.Method,
    Inherited = false,
    AllowMultiple = false)]
public sealed class CategoryAttribute : Attribute
{
    public CategoryAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
