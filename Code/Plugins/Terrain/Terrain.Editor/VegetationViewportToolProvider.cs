using System;
using Diligent.Editor.ViewportTools;

namespace Terrain;

/// Adds both vegetation brushes, the mask one and the prop one, to every viewport tool set
/// that has a scene and a command stack.
public sealed class VegetationViewportToolProvider : IViewportToolProvider
{
    public void CreateTools(ViewportToolManager manager, in ViewportToolHostContext context)
    {
        ArgumentNullException.ThrowIfNull(manager);

        if ((context.Scene == null) || (context.Commands == null))
        {
            return;
        }

        _ = manager.Add(new VegetationPaintTool(context.Scene, context.Commands,
            context.AssetEdits));
        _ = manager.Add(new VegetationScatterTool(context.Scene, context.Commands));
    }
}
