using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Render;

/// The window space overlay coordinator.
///
/// The pair of this and the scene renderer is the engine's two tier model: scene attached UI
/// renders per view inside the compose, and window chrome renders once per target after the
/// scene has been composed onto it.
public interface IScreenRenderer
{
    /// Idempotent and NON OWNING: unregister before dropping.
    void RegisterOverlay(IScreenOverlay overlay);

    void UnregisterOverlay(IScreenOverlay overlay);

    /// Opens ONE load op pass against the target, which must be in the render target state
    /// and is left there, and calls every registered overlay in order with the active
    /// encoder. Does nothing when nothing is registered or the target is invalid.
    ///
    /// <paramref name="encodedTarget"/>, when given, is a UNORM view of the same sRGB texture:
    /// the pass draws through it and the overlays blend encoded values
    /// (ScreenOverlayView.EncodedTarget). <paramref name="safeArea"/> is the window's safe area
    /// (ScreenOverlayView.SafeArea), empty for all of it. <paramref name="preRotation"/> is how
    /// the target's content is turned from the window's picture
    /// (ScreenOverlayView.PreRotation); <paramref name="width"/> and <paramref name="height"/>
    /// stay the target's.
    ///
    /// <paramref name="encodedTarget"/> is NULLABLE where the Beef defaulted it to
    /// `.Invalid`: a C# optional parameter can only default a handle to `default`, which
    /// reports itself invalid but is not equal to Invalid, so null is what "not given" is said
    /// with. <paramref name="safeArea"/> stays a plain optional, a Rectangle's zero being its
    /// empty.
    void RenderOverlays(ICommandEncoder encoder, TextureViewHandle target,
        TextureFormat targetFormat, uint width, uint height, uint frameIndex,
        TextureViewHandle? encodedTarget = null, Rectangle safeArea = default,
        ContentRotation preRotation = ContentRotation.None);
}
