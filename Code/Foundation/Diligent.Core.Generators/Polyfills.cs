using System.ComponentModel;

namespace System.Runtime.CompilerServices;

/// A record's `init` accessor is compiled against this marker, and netstandard2.0 does not carry
/// it. A generator targets netstandard2.0 because that is what Roslyn loads, so the marker is
/// declared here, which is what every generator in the ecosystem does.
[EditorBrowsable(EditorBrowsableState.Never)]
internal static class IsExternalInit
{
}
