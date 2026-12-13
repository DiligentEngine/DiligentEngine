using System;
using Diligent.Editor.ViewportTools;

namespace Terrain;

/// Adds the sculpt, splat and hole brushes to every viewport tool set that has a scene and a
/// command stack.
public sealed class TerrainViewportToolProvider : IViewportToolProvider
{
    public void CreateTools(ViewportToolManager manager, in ViewportToolHostContext context)
    {
        ArgumentNullException.ThrowIfNull(manager);

        if ((context.Scene == null) || (context.Commands == null))
        {
            return;
        }

        _ = manager.Add(new TerrainSculptTool(context.Scene, context.Commands,
            context.AssetEdits));
        _ = manager.Add(new TerrainSplatTool(context.Scene, context.Commands,
            context.AssetEdits));
        _ = manager.Add(new TerrainHoleTool(context.Scene, context.Commands,
            context.AssetEdits));
    }
}
