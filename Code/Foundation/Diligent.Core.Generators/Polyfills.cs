using System.ComponentModel;

// IDE0130, the namespace matching its folder, cannot hold here: the marker only works under the
// name the COMPILER looks it up by, and that name is not this project's.
#pragma warning disable IDE0130

namespace System.Runtime.CompilerServices;

/// A record's `init` accessor is compiled against this marker, and netstandard2.0 does not carry
/// it. A generator targets netstandard2.0 because that is what Roslyn loads, so the marker is
/// declared here, which is what every generator in the ecosystem does.
[EditorBrowsable(EditorBrowsableState.Never)]
internal static class IsExternalInit
{
}
