using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// The pool of GUI canvases.
///
/// The tree and its host are the SUBSYSTEM's to build, not this pool's: building one needs the
/// GUI's context, which a headless scene consumer never has.
///
/// THE BEEF OVERRODE OnComponentDestroyed HERE, and so did the billboards' and the panels' pools:
/// a built component held a reference of its own to the tree, the host and the texture's root, and
/// a component simply REMOVED (rather than rebuilt or carried off with its scene) reached no other
/// path that would let that half go, so the tree never went. The GUI counts no references now, so
/// there is no half to let go: the collector takes a tree nothing holds, `Add` constructs a fresh
/// component rather than reusing a removed one's fields, and taking a host out of the scene's root
/// stays what it always was, the subsystem's sweep of what no component claims.
public sealed class GuiCanvasComponentManager : ResourceBindingComponentManager<GuiCanvasComponent>
{
}
