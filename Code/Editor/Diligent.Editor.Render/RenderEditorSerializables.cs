using Diligent.Core.Serialization;

namespace Diligent.Editor.Render;

/// Registers the profile page's serializable types (the preview scene each profile remembers), so a
/// settings store can rebuild them from a file.
[SerializableRegistry]
public static partial class RenderEditorSerializables
{
    /// The generated registration. THE BEEF ALSO REGISTERED TWO RENAMES here, for the types that
    /// moved from Editor.Scene with this page; decision 5's clean break means no payload of the
    /// Beef's reads here at all, so there is nothing for a rename to rescue. The material page's
    /// two went the same way.
    public static void Register(SerializableRegistry? registry = null) => RegisterAll(registry);
}
