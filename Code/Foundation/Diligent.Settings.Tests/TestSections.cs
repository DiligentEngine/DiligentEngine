using Diligent.Core.Serialization;

namespace Diligent.Settings.Tests;

/// Sections with plain fields, so they round trip on any backend.
[Serialized(1)]
internal sealed partial class GameSettings
{
    public string Profile = "default";
    public string Locale = "en";
}

[Serialized(1)]
internal sealed partial class SectionA
{
    public int A;
}

/// The one a build is made to not know about, so the passthrough has something to preserve.
[Serialized(1)]
internal sealed partial class SectionX
{
    public int X;
    public string Tag = string.Empty;
}

[Serialized(1)]
internal sealed partial class SectionB
{
    public int B;
}

/// The registry for this project's serializable types. The body is generated: every [Serialized]
/// type declared here is registered, and nothing lists them by hand.
[SerializableRegistry]
internal static partial class TestSections
{
}
