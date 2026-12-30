using Diligent.RHI;

namespace Diligent.Render;

/// The per view settings a render is driven with.
public struct ViewSettings
{
    public ClearColor Clear = ClearColor.CornflowerBlue;

    /// This view draws the scene tier overlays (HUD canvases, billboards). A camera rendering into
    /// a texture (a minimap) shows the world without the HUD it is shown in.
    public bool SceneOverlays = true;

    /// The viewport sub rectangle within the target, in pixels. A width of zero means the whole
    /// target.
    public int ViewportX = 0;
    public int ViewportY = 0;
    public uint ViewportWidth = 0;
    public uint ViewportHeight = 0;

    /// The size the scene draws at, when it is not the viewport's: the whole scene chain runs at
    /// this size, and one last pass scales the finished image (its shown part) into the viewport.
    /// Unset draws at the viewport's own size.
    public SceneSize Scene = new SceneSize();

    /// The imported colour target's state handling. The texture is what the graph barriers, and an
    /// invalid handle means the host manages it, in which case the graph touches no barrier at all.
    /// The final state is where the graph leaves it: the render target state to present from, or a
    /// read state for an offscreen target the caller then samples or blits.
    public TextureHandle TargetTexture = TextureHandle.Invalid;
    public ResourceState TargetCurrentState = ResourceState.RenderTarget;
    public ResourceState TargetFinalState = ResourceState.RenderTarget;

    /// The target viewed in its sRGB or UNORM twin format, when its owner made one (a swap
    /// chain's or a viewport's alternate view): what a pass that blends encoded draws through.
    public TextureViewHandle TargetAlternateView = TextureViewHandle.Invalid;

    /// The post tonemap pass (world space sprites, interface and particles drawn after the tone
    /// map) blends the values the target stores, as a browser composites a page, rather than
    /// linear ones: a half transparent white over black is 50% grey on screen, not 73%. The
    /// camera's choice. Needs an sRGB target with an alternate view (TargetAlternateView, or the
    /// frame's own intermediate); blends linear without one.
    public bool EncodedBlending;

    /// The RESOLVED post processing for this view, which the subsystem fills in from the scene's
    /// authored settings and the compose passes read back per view.
    public ViewPostConfig Post = new ViewPostConfig();

    /// What to show instead of the final image. Null is the final image.
    public ViewDebugView? Debug = null;

    /// The opaque per viewport key the RenderScene call carried, null being unkeyed. Pick requests
    /// bind to it: only the view rendered with a matching key answers them.
    ///
    /// An OBJECT where the Beef took `void*`, as Render.Api's own viewport key is and for the same
    /// reason: a C# viewport has no address to hand out, and what the renderer wants of it is an
    /// identity, compared with ReferenceEquals.
    public object? ViewportKey = null;

    /// Which view this is from frame to frame; nought is by its place in the frame's list. The
    /// state a view carries between frames (its previous camera for the motion vectors, the TAA,
    /// SSR, SSGI and exposure histories) follows this key, not the view's position: a render texture
    /// drawn on alternate frames before the main view shifted the main view's position every other
    /// frame, so it read the other view's history.
    public ulong HistoryKey = 0;

    /// Which camera the view is drawn from: nought when the host gives its own, as the editor's
    /// viewport does. When it is not the one the view was drawn from last frame, the state the view
    /// carries between frames starts fresh: a cut, so nothing of the last shot smears into the new
    /// one. The camera itself knows nothing of cuts.
    public ulong CameraKey = 0;

    /// Whether this view may frustum cull its draw list; the frame's global switch still gates it.
    /// A per view override clears it for an A/B of what the cull saves.
    public bool FrustumCull = true;

    public ViewSettings()
    {
    }
}
