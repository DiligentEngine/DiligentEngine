using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Scenes.Resource;

/// The primary object of a scene instance.
///
/// Deliberately minimal: it carries the NAME so the instance materialises and can be
/// discovered, and the world itself lives in the instance's "scene" data stream. A
/// database browsing a thousand scenes reads a thousand names, not a thousand worlds.
[DisplayName("Scene")] // the kind the editor names it by, as File > New does
[Serialized]
public sealed partial class SceneDocument
{
    public string Name = string.Empty;
}
