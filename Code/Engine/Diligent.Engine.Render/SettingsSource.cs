using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Engine.Render;

/// Where a scene settings block's values come from: the scene's own, stored with the scene, or a
/// shared profile asset the block references. The values live in one place, chosen by this, so
/// nothing is copied between them.
///
/// Its cases are reflected: the MCP scene schema names them for an agent.
[Reflect]
public enum SettingsSource : uint
{
    Scene,
    Profile,
}
