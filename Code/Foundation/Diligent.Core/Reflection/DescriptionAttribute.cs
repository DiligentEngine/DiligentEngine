using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// What this IS, in a sentence, for a tooltip or a generated reference page.
///
/// Distinct from <see cref="DisplayNameAttribute"/>, which is a label. A description explains; a
/// display name only names. On types and members alike.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum
        | AttributeTargets.Interface | AttributeTargets.Field | AttributeTargets.Property
        | AttributeTargets.Method,
    Inherited = false,
    AllowMultiple = false)]
public sealed class DescriptionAttribute : Attribute
{
    public DescriptionAttribute(string text)
    {
        Text = text;
    }

    public string Text { get; }
}
