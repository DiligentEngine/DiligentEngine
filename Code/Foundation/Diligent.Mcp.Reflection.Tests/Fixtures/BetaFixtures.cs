using Diligent.Core.Reflection;

namespace Diligent.Mcp.Reflection.Tests.Beta;

/// A SECOND type named Widget, in another namespace. Its whole reason to exist is that
/// type_info's `namespace` argument has to be able to tell the two apart.
[Reflect]
public sealed class Widget
{
    public float Depth;
}
