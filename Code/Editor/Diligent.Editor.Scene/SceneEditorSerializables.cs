namespace Diligent.Editor.Scene;

using Diligent.Core.Serialization;

/// Registers the scene editor's [Serialized] types, so a settings store can rebuild them from a
/// file: the per scene view state (SceneViewSettings and its SceneViewPref).
[SerializableRegistry]
public static partial class SceneEditorSerializables
{
    /// The generated registration.
    public static void Register() => RegisterAll();
}
