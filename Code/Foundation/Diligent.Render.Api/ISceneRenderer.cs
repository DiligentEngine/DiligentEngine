using System.Collections.Generic;
using Diligent.RHI;
using Diligent.Scenes;

namespace Diligent.Render;

/// The scene rendering coordinator.
///
/// A LIGHT SEAM: it names only core, RHI and scene types, so a tool can drive scene rendering
/// without linking the renderer at all.
///
/// One bracket per frame, with any number of views inside it:
///
///     BeginRendering(encoder, frameIndex);
///     RenderScene(sceneA, targetA, ...);
///     RenderScene(sceneB, targetB, ...);
///     EndRendering();
///
/// Beginning resets the shared per frame state once; each render extracts a scene and
/// collects a view over it; ending composes every collected view into the frame. The CALLER
/// owns the encoder, the targets and the frame pacing. The bracket self guards when the
/// renderer is not ready, so it can be driven unconditionally.
public interface ISceneRenderer
{
    /// <paramref name="encoder"/> is the caller's and receives every command of the frame;
    /// <paramref name="frameIndex"/> is the device's ring index.
    void BeginRendering(ICommandEncoder encoder, uint frameIndex);

    /// Collects a scene, seen from its primary camera or from the override, to be drawn into
    /// a target. Between the brackets.
    ///
    /// The <paramref name="viewport"/> is the sub rectangle to render into, and distinct
    /// viewports with their own camera overrides across several calls are what a split screen
    /// is.
    ///
    /// The <paramref name="viewportKey"/> is a STABLE per view identity. When it is given,
    /// this view's scene gizmos come from that key's own debug buffer rather than the scene's
    /// shared one, so an editor viewport can draw a grid that appears ONLY in it and not in a
    /// second view of the same scene. Null keeps the per scene buffer, drawn in every view,
    /// which is what a gameplay view wants. An OBJECT where the Beef took a `void*`: a C#
    /// viewport has no address to hand out, and what the renderer wants is an identity.
    ///
    /// A <paramref name="sceneSize"/> other than the viewport's draws the scene at THAT size
    /// and scales the finished image (its shown part, for a crop) into the viewport, clearing
    /// the target around it black: a game with a fixed render resolution fitted into a window
    /// of another shape. The projection takes that size's aspect. Unset draws at the
    /// viewport's size.
    ///
    /// The two overrides are NULLABLE VALUES where the Beef passed pointers to let a caller
    /// leave them out; nothing dereferences a pointer into the caller's stack either way.
    ///
    /// <paramref name="targetState"/> and <paramref name="sceneSize"/> are nullable for a
    /// different reason: the Beef defaulted them to a CONSTRUCTED value, and a C# optional
    /// parameter can only default a struct to `default`, which is not the same thing. A
    /// default TargetState leaves both resource states Undefined rather than RenderTarget, and
    /// a default SceneSize shows a slice of no width rather than the whole image. So null is
    /// what "the host's back buffer" and "the viewport's size" are said with, and an
    /// implementation substitutes `new TargetState()` and `new SceneSize()`.
    /// <paramref name="viewport"/> stays a plain optional, its zero BEING its default.
    void RenderScene(Scene scene, TextureViewHandle target, TextureFormat targetFormat,
        uint width, uint height, ViewportRect viewport = default,
        CameraOverride? cameraOverride = null, TargetState? targetState = null,
        ViewPostOverride? postOverride = null, object? viewportKey = null,
        ViewDebugView? debugView = null, SceneSize? sceneSize = null);

    /// Composes every collected view into the frame's encoder.
    void EndRendering();

    /// The PREVIOUS frame's graph inventory, for a debug view picker. The rows appended are
    /// the caller's.
    ///
    /// Empty by default, so a light stand in need not implement it.
    void GetDebugResources(List<DebugResourceInfo> outResources) => outResources.Clear();

    /// The scene tier registry. Idempotent and NON OWNING: unregister before dropping.
    void RegisterOverlay(ISceneOverlay overlay);

    void UnregisterOverlay(ISceneOverlay overlay);
}
