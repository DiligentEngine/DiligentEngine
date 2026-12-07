using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Scenes.Resource;

/// The primary object of a prefab instance.
///
/// A DISTINCT type from SceneDocument so a browser, a creator and a picker can tell a
/// prefab from a scene. The stream format behind it is identical, which is what lets a
/// scene editor open a prefab unchanged.
[DisplayName("Prefab")] // the kind the editor names it by, as File > New does
[Serialized]
public sealed partial class PrefabDocument
{
    public string Name = string.Empty;
}
