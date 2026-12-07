namespace Diligent.Graphics;

/// A typed payload a consumer hangs off a RenderWindow.
///
/// The UI layer stashes its root view and renderer here without the host knowing the type.
///
/// The Beef window OWNED whatever was set and deleted it. Here the window disposes what it holds
/// if it is disposable, and drops it otherwise, so a payload holding unmanaged state says so by
/// implementing IDisposable.
public interface IRenderWindowData
{
}
