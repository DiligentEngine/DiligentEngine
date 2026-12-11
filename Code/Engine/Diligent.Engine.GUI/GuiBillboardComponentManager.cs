using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// The pool of GUI billboards, under the same split as the canvases: the trees are the
/// subsystem's to build, and the billboard layer's half of each is dropped in its sweep of what no
/// component claims. See GuiCanvasComponentManager on the destruction hook the Beef needed here.
public sealed class GuiBillboardComponentManager
    : ResourceBindingComponentManager<GuiBillboardComponent>
{
}
