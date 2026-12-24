using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// Four floats a runtime keeps as a colour (a particle's tint, a trail's colour): a reader shows
/// a Float4 marked with it as one colour, as it shows a Color, rather than as its x, y, z and w.
/// <see cref="ShowsAlpha"/> false keeps its alpha out of what is edited.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property,
    Inherited = false,
    AllowMultiple = false)]
public sealed class AsColorAttribute : Attribute
{
    public AsColorAttribute(bool showsAlpha = true)
    {
        ShowsAlpha = showsAlpha;
    }

    public bool ShowsAlpha { get; }
}
