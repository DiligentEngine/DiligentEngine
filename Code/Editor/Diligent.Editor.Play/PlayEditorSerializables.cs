using Diligent.Core.Serialization;

namespace Diligent.Editor.Play;

/// Registers play in editor's serializable types (the Game tab's resolution choice), so a settings
/// store can rebuild them from a file.
[SerializableRegistry]
public static partial class PlayEditorSerializables
{
    /// The generated registration. THE BEEF ALSO REGISTERED A RENAME here, for the Game tab's
    /// settings moving out of Editor.Scene with the tab; decision 5's clean break means no payload
    /// of the Beef's reads here, so there is nothing for a rename to rescue, as with the profile
    /// page's two and the material page's.
    public static void Register(SerializableRegistry? registry = null) => RegisterAll(registry);
}
