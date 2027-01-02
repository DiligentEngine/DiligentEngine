namespace Diligent.Engine.GUI;

using Diligent.Scenes;

/// The pool of GUI world panels, under the same split as the canvases: the texture and the root's
/// input are the subsystem's to sweep. See GuiCanvasComponentManager on the destruction hook the
/// Beef needed here.
public sealed class GuiWorldPanelComponentManager
    : ResourceBindingComponentManager<GuiWorldPanelComponent>
{
}
