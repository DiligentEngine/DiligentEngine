using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Scenes;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Profiling;
using Diligent.Render;
using Diligent.RenderGraph;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Scenes;

// Both the RHI and the resource system have a ResourceState, and this file means the RHI's: a
// texture's layout, not whether an asset has loaded.
using ResourceState = Diligent.RHI.ResourceState;
using Diligent.Shaders;
using Diligent.VFS;
using static Diligent.Core.Hashing;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Render;

/// The application level renderer: it owns the frame, the renderer registry and the per scene
/// snapshots, and draws what extraction produced.
///
/// It renders rather than ticks, which is why it sorts LATE: everything that moves has
/// already moved by the time it runs.
public sealed class RenderSubsystem : Subsystem, ISceneObserver, ISceneRenderer, IScreenRenderer,
    IDisposable
{
    /// Debug builds compare each mesh scene with a fresh extraction this often (in syncs).
    private const uint MeshSceneCheckInterval = 120;

    /// BORROWED: the owner outlives the subsystem.
    private readonly IDevice m_device;
    private readonly uint m_framesInFlight;

    private readonly ShaderSystemHost m_shaderHost = new ShaderSystemHost();

    /// BORROWED from the application: where the engine's shader corpus is read from.
    private readonly IFileSystem? m_dataFileSystem;

    private readonly RendererRegistry m_registry = new RendererRegistry();

    /// Per scene contributors, BORROWED, and cleared when their scene is destroyed.
    private readonly List<SceneProvider> m_providers = [];

    private readonly OverlayRegistry<ISceneOverlay> m_sceneOverlays = new OverlayRegistry<ISceneOverlay>();
    private readonly OverlayRegistry<IScreenOverlay> m_screenOverlays = new OverlayRegistry<IScreenOverlay>();

    // ---- the snapshot pool ----
    //
    // One snapshot per scene per frame, REUSED across frames rather than reallocated, with the
    // owners recorded alongside so two views of one scene share the extraction instead of
    // doing it twice.
    private readonly List<ExtractedScene> m_scenes = [];
    private readonly List<Scene?> m_snapshotOwners = [];

    /// Per worker extraction state, provisioned once a frame.
    private readonly RenderContext m_renderContext = new RenderContext();

    /// The level every view draws at (QualityFor), and a viewport's own, each owned.
    private readonly RenderQualitySettings m_quality = new RenderQualitySettings();
    private readonly Dictionary<object, RenderQualitySettings> m_viewportQuality = [];

    /// SetMeshScenes: a scene's retained meshes and what keeps them in step with it.
    private readonly Dictionary<Scene, RetainedMeshes> m_meshScenes = [];

    // ---- debug draw destinations ----
    private readonly DebugDraw m_debugGlobal = new DebugDraw();
    private readonly DebugDraw m_debugScreen = new DebugDraw();
    private readonly Dictionary<Scene, DebugDraw> m_debugScenes = [];
    private readonly Dictionary<object, DebugDraw> m_debugViews = [];

    /// The scenes whose target cameras rendered this frame. BORROWED.
    private readonly List<Scene> m_targetScenes = [];

    /// RenderTargetCameras' list, kept between frames.
    private readonly List<TargetCameraView> m_targetViews = [];

    /// The PREVIOUS frame's graph inventory, taken at compose time while the graph still holds
    /// it: the next begin rebuilds the graph and it would be gone.
    private readonly List<DebugResourceInfo> m_debugResourceSnapshot = [];

    /// BORROWED from the host above.
    private ShaderSystem? m_shaders;

    private RenderFrame? m_frame;

    /// The GPU picker, created on the first request; owned, and freed after the frame.
    private PickSystem? m_pickSystem;

    // ---- the pass set, all OWNED and all OPTIONAL ----
    //
    // Every one of these degrades rather than fails: no clustering falls back to the shader's
    // all lights path, no shadows renders unshadowed, no lighting leaves flat ambient, and no
    // tonemap writes the target directly. That is what lets the renderer come up on a machine
    // that cannot do all of it.
    private PipelineStateCache? m_psoCache;
    private MaterialSystem? m_materialSystem;
    private MeshRenderer? m_meshRenderer;
    private SpriteRenderer? m_spriteRenderer;
    private ClusterSystem? m_clusterSystem;
    private TonemapPass? m_tonemapPass;
    private ShadowSystem? m_shadowSystem;
    private IBLSystem? m_iblSystem;
    private ReflectionProbeSystem? m_probeSystem;
    private SkyPass? m_skyPass;
    private BloomPass? m_bloomPass;
    private TaaPass? m_taaPass;
    private AoPass? m_aoPass;
    private SsrPass? m_ssrPass;
    private SsgiPass? m_ssgiPass;
    private FxaaPass? m_fxaaPass;
    private DebugBlitPass? m_debugBlitPass;
    private DecalPass? m_decalPass;
    private DistortionPass? m_distortionPass;
    private DebugDrawPass? m_debugPass;
    private ExposurePass? m_exposurePass;

    private int m_sceneCount;

    /// Read once, from the environment, so an occlusion debug view can be forced on without a
    /// rebuild when comparing backends.
    private bool m_aoDebugEnvRead;
    private int m_aoDebugEnv;

    // ---- global post override ----
    //
    // Exposure, bloom and the rest are AUTHORED per scene and resolved per view. These stay as
    // a GLOBAL override for a sample's debug panel: touching ANY of them latches the flag, and
    // the resolve then prefers these over what the scene authored. Left alone, which is the
    // editor's path, the scene's own settings drive.
    private bool m_globalPostActive;
    private float m_exposure = 1.0f;

    /// The WIND sway's clock.
    private float m_timeSeconds;
    private bool m_bloomEnabled = true;
    private float m_bloomIntensity = 0.05f;
    private float m_bloomThreshold = 1.0f;
    private float m_bloomKnee = 0.6f;

    /// Partial by default, because full darkens a curved surface more than it should.
    private AoMode m_aoMode = AoMode.Off;
    private float m_aoStrength = 0.6f;
    private float m_aoRadius = 0.5f;
    private float m_aoIntensity = 1.0f;

    /// A pure renderer toggle rather than an override, so it does NOT latch.
    private int m_aoDebug;
    private bool m_ssrEnabled;
    private SsrParams m_ssrParams = new SsrParams();

    /// The ceiling the device reported, filled once the passes are built.
    private uint m_maxMsaaSamples = 1;

    /// Null means multisampling is unavailable, whatever the device reports.
    private MsaaResolvePass? m_msaaResolvePass;
    private bool m_instanceSharing = true;

    /// On by default; `--no-mesh-scene` draws plain meshes from extraction, the path a mesh
    /// scene is compared against.
    private bool m_meshScenesOn = true;

    /// What the scenes' references resolve through, asked each frame (it may be replaced).
    private Func<ResourceManager?>? m_meshSceneResources;

    private bool m_viewCulling = true;
    private bool m_fxaaEnabled;
    private float m_fxaaSubpixel = 0.75f;
    private bool m_taaEnabled;
    private float m_taaBlend = 0.97f;
    private float m_taaGamma = 1.25f;

    /// How fast the history drops with motion, per pixel of motion a frame.
    private float m_taaMotionScale = 1.0f / 32.0f;

    /// Counts BeginRendering: a target camera's interval runs on it.
    private ulong m_frameNumber;

    /// Inside RenderTargetCameras: its views render no targets of their own and draw no
    /// scene debug lines or scene tier overlays.
    private bool m_renderingTargets;

    // ---- the screen overlay attachment ----
    //
    // A stencil buffer for the screen tier's stencil then cover fills, cached at the target
    // size. A resize destroys the old pair (the device keeps it while a frame in flight reads
    // it) and recreates at the new size.
    private bool m_overlayDsProbed;
    private TextureFormat m_overlayDsFormat = TextureFormat.Undefined;
    private TextureHandle m_overlayDsTexture = TextureHandle.Invalid;
    private TextureViewHandle m_overlayDsView = TextureViewHandle.Invalid;
    private uint m_overlayDsWidth;
    private uint m_overlayDsHeight;

    /// The screen overlays on the GPU as the profiler's `gui.screen`: a timer for each
    /// RenderOverlays call of a frame, in call order (an editor draws a game's overlays once for
    /// each view of it), since a timer measures one pass a frame.
    private readonly List<GpuPassTimer> m_overlayTimers = [];

    private ulong m_overlayTimerFrame = ulong.MaxValue;
    private int m_overlayTimersUsed;

    /// The data mount is BORROWED: the application resolves the data root, owns the mount and
    /// outlives every subsystem it hands it to.
    public RenderSubsystem(IDevice device, uint framesInFlight, IFileSystem? dataFileSystem)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_dataFileSystem = dataFileSystem;
    }

    /// Renders rather than ticks, so it runs after everything that moves has moved.
    public override int UpdateOrder => 1000;

    /// Ready once the frame exists. Everything below it is inert until then, which is what a
    /// machine with no shaders gets rather than a crash.
    public bool IsReady => m_frame != null;

    public IDevice Device => m_device;

    public ShaderSystem? Shaders => m_shaders;

    public uint FramesInFlight => m_framesInFlight;

    // ---- extension seam --------------------------------------------------------------------

    /// The BUILT IN mesh renderer's registration id, which is what mesh shaped data routes to.
    /// A producer of MeshRenderData outside the extractor stamps THIS, never a literal nought.
    public ushort MeshRendererId => (m_meshRenderer != null) ? m_meshRenderer.RendererId : (ushort)0;

    /// Whether any global setter has been touched. Until one is, the scene's authored settings
    /// are what resolve.
    public bool GlobalPostActive => m_globalPostActive;

    /// The application's run clock in seconds, handed to the frame every time rendering
    /// begins: the WIND vertex sway's phase. Not a post setting, so it does not take the
    /// global override with it.
    public float TimeSeconds
    {
        get => m_timeSeconds;
        set => m_timeSeconds = value;
    }

    /// The linear multiplier the tonemap applies.
    public float Exposure
    {
        get => m_exposure;
        set
        {
            m_exposure = value;
            m_globalPostActive = true;
        }
    }

    /// Off skips the whole pyramid rather than running it at zero strength.
    public bool BloomEnabled
    {
        get => m_bloomEnabled;
        set
        {
            m_bloomEnabled = value;
            m_globalPostActive = true;
        }
    }

    public float BloomIntensity
    {
        get => m_bloomIntensity;
        set
        {
            m_bloomIntensity = value;
            m_globalPostActive = true;
        }
    }

    public float BloomThreshold
    {
        get => m_bloomThreshold;
        set
        {
            m_bloomThreshold = value;
            m_globalPostActive = true;
        }
    }

    public float BloomKnee
    {
        get => m_bloomKnee;
        set
        {
            m_bloomKnee = value;
            m_globalPostActive = true;
        }
    }

    public AoMode AoMode
    {
        get => m_aoMode;
        set
        {
            m_aoMode = value;
            m_globalPostActive = true;
        }
    }

    /// The composite amount.
    public float AoStrength
    {
        get => m_aoStrength;
        set
        {
            m_aoStrength = value;
            m_globalPostActive = true;
        }
    }

    /// The world space radius the estimator searches.
    public float AoRadius
    {
        get => m_aoRadius;
        set
        {
            m_aoRadius = value;
            m_globalPostActive = true;
        }
    }

    public float AoIntensity
    {
        get => m_aoIntensity;
        set
        {
            m_aoIntensity = value;
            m_globalPostActive = true;
        }
    }

    /// Which intermediate the occlusion pass shows. A frame global debug view, NOT an
    /// override, so it deliberately does not latch the flag.
    public int AoDebug
    {
        get => m_aoDebug;
        set => m_aoDebug = value;
    }

    public bool SsrEnabled
    {
        get => m_ssrEnabled;
        set
        {
            m_ssrEnabled = value;
            m_globalPostActive = true;
        }
    }

    /// The reflection pass's parameters, edited in place where the Beef handed out a pointer to
    /// the field.
    public ref SsrParams SsrParams => ref m_ssrParams;

    /// The quality level every view draws at (the player's, from its project and preset; the
    /// engine's own highest until a host sets one): its MSAA count and antialiasing, and its
    /// tiers over what each scene asks for. The count is clamped per view to the device. Not
    /// part of the global override: the host's, applied over either. BORROWED; SetQuality
    /// copies.
    public RenderQualitySettings Quality => m_quality;

    /// Builds the instance data once and shares it between the depth prepass and the forward
    /// pass, rather than filling it twice.
    public bool InstanceSharing
    {
        get => m_instanceSharing;
        set => m_instanceSharing = value;
    }

    /// Whether camera views draw their plain meshes from a retained mesh scene kept per scene
    /// (fed from what changed) instead of from the frame's extracted items. Turned off, the
    /// scenes' meshes stop being kept and extraction draws them.
    public bool MeshScenes
    {
        get => m_meshScenesOn;
        set
        {
            if (!value && m_meshScenesOn)
            {
                ForgetMeshScenes();
            }

            m_meshScenesOn = value;
        }
    }

    /// Skips renderables outside the camera frustum, per view. A no op for a benchmark that
    /// frames everything and a win for a real scene with much off screen. Shadow casters are
    /// gathered separately, so culling the camera view never drops a shadow.
    public bool ViewCulling
    {
        get => m_viewCulling;
        set => m_viewCulling = value;
    }

    /// The fallback when temporal is off. Ignored while it is on.
    public bool FxaaEnabled
    {
        get => m_fxaaEnabled;
        set
        {
            m_fxaaEnabled = value;
            m_globalPostActive = true;
        }
    }

    public float FxaaSubpixel
    {
        get => m_fxaaSubpixel;
        set
        {
            m_fxaaSubpixel = value;
            m_globalPostActive = true;
        }
    }

    public bool TaaEnabled
    {
        get => m_taaEnabled;
        set
        {
            m_taaEnabled = value;
            m_globalPostActive = true;
        }
    }

    /// The history weight, which is what stability trades against ghosting.
    public float TaaBlend
    {
        get => m_taaBlend;
        set
        {
            m_taaBlend = value;
            m_globalPostActive = true;
        }
    }

    public float TaaGamma
    {
        get => m_taaGamma;
        set
        {
            m_taaGamma = value;
            m_globalPostActive = true;
        }
    }

    /// How fast the history is dropped as things move.
    public float TaaMotionScale
    {
        get => m_taaMotionScale;
        set => m_taaMotionScale = value;
    }

    // ---- debug draw -------------------------------------------------------------------------
    //
    // Destinations by WHERE the draw lands. Global goes into every view; a scene's goes into
    // every view OF THAT SCENE, so two scenes side by side do not bleed into each other; a
    // view's goes only into the one view whose key matches, which keeps an editor viewport's
    // grid out of a second view of the same scene; the screen one is drawn ONCE over the whole
    // window, so a three dimensional call there has no camera and is ignored.

    public DebugDraw DebugGlobal => m_debugGlobal;

    public DebugDraw DebugScreen => m_debugScreen;

    /// A view's history key: the viewport's key, a render texture's view (invalid for the
    /// window's target), the scene and the viewport's corner. Never nought.
    public static ulong HistoryKeyFor(object? viewportKey, TextureViewHandle targetView,
        ulong sceneSerial, int x, int y)
    {
        ulong hash = FnvOffsetBasis;
        void Mix(ulong value) => hash = unchecked((hash ^ value) * FnvPrime);

        // The key's identity, where the Beef mixed its address: a reference has none to mix,
        // and what both want is "the same viewport the same key every frame".
        Mix((viewportKey != null)
            ? (ulong)(uint)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(viewportKey)
            : 0);

        // The handle's own value: the same view the same key every frame. Its KEY, the index and
        // generation together, where the Beef mixed its hash code: a C# handle's hash code is
        // the key truncated to 32 bits, so the first view a pool hands out would hash to nought
        // and key its history as the window's target does.
        Mix(targetView.IsValid ? targetView.Key : 0);
        Mix(sceneSerial);
        Mix(((ulong)(uint)x << 32) | (uint)y);
        return (hash != 0) ? hash : 1;
    }

    /// Registers an external renderer, BORROWED, and hands back the dispatch id to stamp on
    /// its render data. The pipeline drives the whole registry per frame.
    public ushort RegisterRenderer(Renderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);

        m_registry.Register(renderer);
        return renderer.RendererId;
    }

    /// Removes a renderer registered above (a plugin's part, as it unloads). The caller frees
    /// its GPU resources only once the frames in flight that used them have finished.
    public void UnregisterRenderer(Renderer renderer) => m_registry.Unregister(renderer);

    /// Registers a render data provider FOR a scene, BORROWED. It is invoked during that
    /// scene's extraction and dropped when the scene is destroyed.
    public void RegisterProvider(Scene scene, IRenderDataProvider provider) =>
        m_providers.Add(new SceneProvider(scene, provider));

    /// Removes `provider` from every scene it was registered for (its plugin unloading while
    /// the scenes live on).
    public void UnregisterProvider(IRenderDataProvider provider)
    {
        for (int i = m_providers.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_providers[i].Provider, provider))
            {
                m_providers.RemoveAt(i);
            }
        }
    }

    /// Whether `provider` is registered for `scene` (its extraction will call it).
    public bool HasProvider(Scene scene, IRenderDataProvider provider)
    {
        foreach (SceneProvider entry in m_providers)
        {
            if (ReferenceEquals(entry.Scene, scene) && ReferenceEquals(entry.Provider, provider))
            {
                return true;
            }
        }

        return false;
    }

    /// The frame delta reaches the pipeline, where the auto exposure eases against it.
    public override void Update(float deltaTime) => m_frame?.SetDeltaSeconds(deltaTime);

    /// Drops everything keyed on a scene that is going away.
    ///
    /// The providers are borrowed and about to dangle. The debug list has to go for a second
    /// reason: the map is keyed on the scene itself and anything may mint an entry, so without
    /// this every reload leaks one.
    public void OnDestroying(Scene scene)
    {
        for (int i = m_providers.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_providers[i].Scene, scene))
            {
                m_providers.RemoveAt(i);
            }
        }

        _ = m_debugScenes.Remove(scene);

        // Its retained meshes: the feeder lets go of the scene's lists while the scene is still
        // here.
        if (m_meshScenes.Remove(scene, out RetainedMeshes? retained))
        {
            m_meshRenderer?.ForgetMeshScene(retained.Meshes);
            retained.Dispose();
        }
    }

    /// The shadow textures and the environment's prefiltered maps are shared by every view, so
    /// they follow this level's tiers, not a viewport's.
    public void SetQuality(RenderQualitySettings quality)
    {
        ArgumentNullException.ThrowIfNull(quality);

        quality.CopyTo(m_quality);
        ApplyShadowResolution();
        ApplyEnvironmentResolution();
    }

    /// A level for the views drawn with `viewportKey` alone (a Game tab plays at its game's
    /// level while the editor's own views keep theirs), copied, until cleared.
    public void SetViewportQuality(object viewportKey, RenderQualitySettings quality)
    {
        ArgumentNullException.ThrowIfNull(viewportKey);
        ArgumentNullException.ThrowIfNull(quality);

        if (m_viewportQuality.TryGetValue(viewportKey, out RenderQualitySettings? existing))
        {
            quality.CopyTo(existing);
            return;
        }

        RenderQualitySettings own = new RenderQualitySettings();
        quality.CopyTo(own);
        m_viewportQuality[viewportKey] = own;
    }

    public void ClearViewportQuality(object viewportKey)
    {
        ArgumentNullException.ThrowIfNull(viewportKey);

        _ = m_viewportQuality.Remove(viewportKey);
    }

    /// The level the views drawn with `viewportKey` take: its own, else the global one.
    /// BORROWED.
    public RenderQualitySettings QualityFor(object? viewportKey)
    {
        if ((viewportKey != null)
            && m_viewportQuality.TryGetValue(viewportKey, out RenderQualitySettings? own))
        {
            return own;
        }

        return m_quality;
    }

    /// The post processing a view of `scene` drawn with `viewportKey` gets: the global override
    /// once one of its setters was called, else the scene's authored settings (or its
    /// profile's); either way under that view's quality level, whose antialiasing the global
    /// override's own replaces.
    public ViewPostConfig ViewPost(Scene scene, object? viewportKey = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        ViewPostConfig post = new ViewPostConfig();
        PostProcessSystem? system = scene.GetSystem<PostProcessSystem>();
        if (m_globalPostActive)
        {
            post.Exposure = m_exposure;

            // The legacy global API has no operator toggle.
            post.AgxTonemap = true;
            post.BloomEnabled = m_bloomEnabled;
            post.BloomThreshold = m_bloomThreshold;
            post.BloomKnee = m_bloomKnee;
            post.BloomIntensity = m_bloomIntensity;
            post.AoMode = (uint)m_aoMode;
            post.AoStrength = m_aoStrength;
            post.AoRadius = m_aoRadius;
            post.AoIntensity = m_aoIntensity;
            post.TaaEnabled = m_taaEnabled;
            post.TaaBlend = m_taaBlend;
            post.TaaGamma = m_taaGamma;
            post.FxaaEnabled = m_fxaaEnabled;
            post.FxaaSubpixel = m_fxaaSubpixel;
            post.SsrEnabled = m_ssrEnabled;
            post.SsrIntensity = m_ssrParams.Intensity;
        }
        else if (system != null)
        {
            // The scene's, or its profile's.
            post = ScenePost.Resolve(system.Effective);
        }

        // A fade (a sequence's) is the scene's at run time, over either.
        if (system != null)
        {
            ScreenFade fade = system.Fade;
            post.Fade = new Float4(fade.Color.R, fade.Color.G, fade.Color.B,
                System.Math.Clamp(fade.Amount, 0.0f, 1.0f));
        }

        // The view's quality level over either: its MSAA count, its tiers over the effects and
        // its antialiasing, unless a debug panel set its own.
        QualityApply.Apply(ref post, QualityFor(viewportKey), !m_globalPostActive);
        return post;
    }

    /// Whether this EXACT count is usable on the active device.
    ///
    /// The valid set is not contiguous, since some backends offer only one and four, so a
    /// menu has to ask per count rather than assume everything up to a ceiling.
    public bool SupportsMsaaSamples(uint count)
    {
        // One is always available, and is what off means.
        if (count <= 1)
        {
            return true;
        }

        // Multisampling needs the resolve pass. Without it only one is usable however capable
        // the hardware is.
        if (m_msaaResolvePass == null)
        {
            return false;
        }

        return (count <= m_maxMsaaSamples) && m_device.SupportsSampleCount(count);
    }

    /// The manager the scenes' references resolve through, asked each frame since it may be
    /// replaced: a reload behind a reference is seen through it, and a new one describes every
    /// mesh again.
    public void SetMeshSceneResources(Func<ResourceManager?>? resources) =>
        m_meshSceneResources = resources;

    /// A scene's retained meshes, made on first use and brought up to date: RenderScene calls
    /// it on a scene's first view of a frame while mesh scenes are on.
    public MeshScene SyncMeshScene(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        using (ProfileScope("Render.MeshSceneSync"))
        {
            ResourceManager? resources = m_meshSceneResources?.Invoke();
            if (!m_meshScenes.TryGetValue(scene, out RetainedMeshes? retained))
            {
                retained = new RetainedMeshes(scene, resources);
                m_meshScenes[scene] = retained;
            }

            if (!ReferenceEquals(retained.Resources, resources))
            {
                if (resources != null)
                {
                    retained.Feeder.SetResources(resources);
                }

                retained.Resources = resources;
            }

            using (ProfileScope("MeshScene.BeginFrame"))
            {
                // Last frame's changes went up with last frame.
                retained.Meshes.BeginFrame();
            }

            retained.Feeder.Sync();
#if DEBUG
            if ((++retained.Syncs % MeshSceneCheckInterval) == 0)
            {
                CheckMeshScene(scene, retained);
            }
#endif
            return retained.Meshes;
        }
    }

    /// A scene's retained meshes as they stand, or null (off, or not drawn yet).
    public MeshScene? MeshSceneOf(Scene scene) =>
        m_meshScenes.TryGetValue(scene, out RetainedMeshes? retained) ? retained.Meshes : null;

    /// Last frame's totals, summed over views. Both nought when culling was off.
    public void ViewCullStats(out uint culled, out uint total)
    {
        if (m_frame != null)
        {
            m_frame.CullStats(out culled, out total);
            return;
        }

        culled = 0;
        total = 0;
    }

    public DebugDraw DebugScene(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (m_debugScenes.TryGetValue(scene, out DebugDraw? existing))
        {
            return existing;
        }

        DebugDraw created = new DebugDraw();
        m_debugScenes[scene] = created;
        return created;
    }

    public DebugDraw DebugView(object viewportKey)
    {
        ArgumentNullException.ThrowIfNull(viewportKey);

        if (m_debugViews.TryGetValue(viewportKey, out DebugDraw? existing))
        {
            return existing;
        }

        DebugDraw created = new DebugDraw();
        m_debugViews[viewportKey] = created;
        return created;
    }

    // ---- GPU picking ------------------------------------------------------------------------

    /// Asks for the entities under a viewport rect, in the coordinates of the viewport's last
    /// RenderScene. Returns the request id, or PickSystem.InvalidRequest for a null key. The
    /// pass is declared in the next frame that renders the viewport, and the result is
    /// readable a couple of frames later through TryTakePickResult.
    public uint RequestPick(object? viewportKey, int x, int y, uint width = 1, uint height = 1)
    {
        if (viewportKey == null)
        {
            return PickSystem.InvalidRequest;
        }

        EnsurePickSystem();
        return m_pickSystem!.Request(viewportKey, new PickRect(x, y, width, height));
    }

    /// Takes a finished request's hits. False while it is still in flight, or once it has
    /// expired or been cancelled.
    public bool TryTakePickResult(uint request, PickResult outResult) =>
        (m_pickSystem != null) && m_pickSystem.TryTakeResult(request, outResult);

    public bool IsPickPending(uint request) =>
        (m_pickSystem != null) && m_pickSystem.IsPending(request);

    /// Drops every request against a viewport: for a viewport closing while a pick is in
    /// flight.
    public void CancelPicks(object viewportKey) => m_pickSystem?.Cancel(viewportKey);

    // ---- environment source -----------------------------------------------------------------

    /// Sets the scene's equirectangular environment, as four floats per texel.
    ///
    /// The image based lighting rebuilds from it when the sky mode asks for one. A COPY is
    /// taken and uploaded next frame, and it is a no op where lighting is unavailable.
    public void SetSkyEquirect(uint width, uint height, ReadOnlySpan<float> rgba) =>
        m_iblSystem?.SetEquirect(width, height, rgba);

    /// Sets the scene's cube environment: six faces concatenated in the usual axis order.
    public void SetSkyCubemap(uint faceSize, ReadOnlySpan<byte> sixFaces) =>
        m_iblSystem?.SetCubemap(faceSize, sixFaces);

    // ---- the frame ---------------------------------------------------------------------------

    /// Opens the frame: hands the renderer everything it needs for it, then begins recording.
    public void BeginRendering(ICommandEncoder encoder, uint frameIndex)
    {
        if (m_frame == null)
        {
            return;
        }

        // A shader reload (throttled inside the provider): the passes destroy and rebuild their
        // version stamped pipelines; the device keeps the old ones while frames in flight use
        // them.
        m_shaders?.PumpReloads();

        m_sceneCount = 0;
        m_targetScenes.Clear();
        m_frameNumber++;

        // Per frame tags, which is what lets two views of one scene share its snapshot.
        m_snapshotOwners.Clear();
        for (int i = 0; i < m_scenes.Count; i++)
        {
            m_snapshotOwners.Add(null);
        }

        // One slot per worker, or a single one where there is no job system.
        uint slotCount = GlobalJobSystem.Has ? (uint)GlobalJobSystem.Current!.SlotCount : 1;
        m_renderContext.BeginFrame(slotCount);

        m_frame.SetExposure(m_exposure);

        // The previous value stays behind in the frame, for the motion vectors.
        m_frame.SetTime(m_timeSeconds);
        m_frame.SetBloom(m_bloomEnabled ? m_bloomIntensity : 0.0f, m_bloomThreshold, m_bloomKnee);
        m_frame.SetTaa(m_taaEnabled, m_taaBlend, m_taaGamma, m_taaMotionScale);

        // A debug harness: the environment can force the occlusion debug channel to screen, so
        // the reconstruction can be compared across backends without a rebuild.
        if (!m_aoDebugEnvRead)
        {
            m_aoDebugEnvRead = true;
            string? value = Environment.GetEnvironmentVariable("ENV_AO_DEBUG");
            if (!string.IsNullOrEmpty(value) && char.IsDigit(value[0]))
            {
                m_aoDebugEnv = value[0] - '0';
            }
        }

        if (m_aoDebugEnv != 0)
        {
            m_aoDebug = m_aoDebugEnv;
        }

        m_frame.SetAo(m_aoMode, m_aoStrength, m_aoRadius, m_aoIntensity, m_aoDebug);
        m_frame.SetFxaa(m_fxaaEnabled, m_fxaaSubpixel);
        m_frame.SetInstanceSharing(m_instanceSharing);
        m_frame.SetViewCulling(m_viewCulling);
        m_frame.SetDebug(m_debugPass, m_debugGlobal, m_debugScreen);
        m_frame.SetSceneOverlays(m_sceneOverlays.LiveItems);
        m_frame.SetDecal(m_decalPass);
        m_frame.SetDistortion(m_distortionPass);
        m_frame.SetSsr(m_ssrPass);
        m_frame.SetSsgi(m_ssgiPass);
        m_frame.SetSsrParams(m_ssrEnabled, m_ssrParams);
        m_frame.SetMsaaResolve(m_msaaResolvePass);
        m_frame.SetProbes(m_probeSystem);

        // The probe records re-accumulate per scene, so they start empty each frame.
        m_probeSystem?.BeginFrame();

        m_frame.Begin(encoder, frameIndex);
    }

    public void RenderScene(Scene scene, TextureViewHandle target, TextureFormat targetFormat,
        uint width, uint height, ViewportRect viewport = default,
        CameraOverride? cameraOverride = null, TargetState? targetState = null,
        ViewPostOverride? postOverride = null, object? viewportKey = null,
        ViewDebugView? debugView = null, SceneSize? sceneSize = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if ((m_frame == null) || !target.IsValid)
        {
            return;
        }

        TargetState state = targetState ?? new TargetState();
        SceneSize size = sceneSize ?? new SceneSize();

        // ONE extraction per scene per frame: a scene rendered through several views, which is
        // what a split screen is, shares one snapshot, so the per scene shadow, probe and image
        // based lighting work grouped on the snapshot downstream runs once rather than per
        // view. Scenes must not mutate between the renders of one frame, which is the bracket's
        // contract.
        ExtractedScene? snapshot = null;
        for (int i = 0; i < m_sceneCount; i++)
        {
            if (ReferenceEquals(m_snapshotOwners[i], scene))
            {
                snapshot = m_scenes[i];
                break;
            }
        }

        bool firstSight = snapshot == null;

        // The view's camera, resolved BEFORE extraction: its position rides on the snapshot for
        // the producers that thin by distance (vegetation's fade).
        ViewCamera camera = new ViewCamera();

        // The camera's entity; none when the host gives its own.
        EntityHandle cameraEntity = EntityHandle.Invalid;

        // The default backdrop, for a scene with no primary camera: linear, as the cameras'
        // authored colours are decoded.
        Color clearColor = new CameraOverride().ClearColor;
        if (cameraOverride != null)
        {
            camera = cameraOverride.Value.Camera;
            clearColor = cameraOverride.Value.ClearColor;
        }
        else
        {
            // The clear comes from the camera.
            // The projection takes the shape of what the scene draws at: its own size, else
            // the viewport, else the whole target.
            float aspectWidth = width;
            float aspectHeight = height;
            if (size.IsSet)
            {
                aspectWidth = size.Width;
                aspectHeight = size.Height;
            }
            else if (!viewport.IsFullTarget && (viewport.Height > 0))
            {
                aspectWidth = viewport.Width;
                aspectHeight = viewport.Height;
            }

            if (RenderExtract.ExtractPrimaryCamera(scene, ref camera, out Color cameraClear,
                out EntityHandle picked,
                (aspectHeight > 0.0f) ? (aspectWidth / aspectHeight) : 0.0f))
            {
                clearColor = cameraClear;
                cameraEntity = picked;

                // A game's view ray goes through it.
                scene.GetSystem<CameraComponentManager>()?.SetDrawnCamera(camera);
            }
        }

        if (firstSight)
        {
            snapshot = AcquireScene();
            while (m_snapshotOwners.Count < m_sceneCount)
            {
                m_snapshotOwners.Add(null);
            }

            m_snapshotOwners[m_sceneCount - 1] = scene;

            using (ProfileScope("Render.Extract"))
            {
                if (m_meshScenesOn)
                {
                    // The scene's plain meshes are its mesh scene's, brought up to date from
                    // what changed; only the parts it does not draw (blended slots) are
                    // extracted as items.
                    snapshot.Reset();
                    _ = SyncMeshScene(scene);
                    if (m_meshScenes.TryGetValue(scene, out RetainedMeshes? retained))
                    {
                        RenderExtract.ExtractMeshItemsInto(scene, retained.Feeder.ItemMeshes,
                            snapshot);
                    }
                }
                else
                {
                    // Parallel where the job system is up, and it resets the snapshot itself.
                    RenderExtract.ExtractSceneInto(scene, snapshot, m_renderContext);
                }

                // After the reset, before the providers read it.
                snapshot.SetViewOrigin(camera.Position);

                // The instanced sets: one item each, so O(1) a frame rather than per instance.
                RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);

                // Billboards, into the same snapshot and after the meshes.
                if (m_spriteRenderer != null)
                {
                    RenderExtract.ExtractSpritesInto(scene, snapshot,
                        m_spriteRenderer.RendererId);
                }

                // Screen space decals, which are the decal pass rather than the renderer path.
                RenderExtract.ExtractDecalsInto(scene, snapshot);

                // Lights are shading inputs, not draws.
                RenderExtract.ExtractLightsInto(scene, snapshot);
                RenderExtract.ExtractReflectionProbesInto(scene, snapshot);
                RenderExtract.ExtractEnvironmentInto(scene, snapshot);

                // The level's shadows over the scene's.
                QualityApply.Apply(snapshot, QualityFor(viewportKey));

                // A new scene restarts the views' history (the auto exposure snaps to it).
                snapshot.SetSceneSerial(scene.Serial);

                // Downstream systems, particles and world space UI among them, registered for
                // THIS scene contribute into the same snapshot, which is what keeps the
                // renderer ignorant of their types.
                foreach (SceneProvider provider in m_providers)
                {
                    if (ReferenceEquals(provider.Scene, scene))
                    {
                        provider.Provider.ExtractRenderData(snapshot);
                    }
                }

                // Past the view's budget, the least of the lights are the ones cut.
                snapshot.RankLights();

                // Maps the probes onto persistent array slots; the capture itself is later.
                m_probeSystem?.Assign(snapshot, snapshot.ReflectionProbes);
            }
        }

        // After extraction, so the snapshot this frame's views share exists, and before this
        // view, so what samples a target this frame sees this frame's image.
        RenderTargetCameras(scene);

        bool encodedBlending = RenderExtract.BlendsEncoded(scene, cameraEntity,
            (cameraOverride != null) && !m_renderingTargets);

        ViewSettings settings = new ViewSettings
        {
            Clear = new ClearColor(clearColor.R, clearColor.G, clearColor.B, clearColor.A),
            SceneOverlays = !m_renderingTargets,
            ViewportX = viewport.X,
            ViewportY = viewport.Y,
            ViewportWidth = viewport.Width,
            ViewportHeight = viewport.Height,
            Scene = size,

            // The picker matches requests to views by this key.
            ViewportKey = viewportKey,

            // Who this view is from frame to frame, for the state it carries between frames (the
            // motion vectors' previous camera, the TAA, SSR, SSGI and exposure histories): its
            // viewport's key (an editor page, the Game tab), or a render texture's own view
            // (target cameras), with the scene and the viewport's corner (split screen). Not the
            // window's target: its view changes with the swapchain image.
            HistoryKey = HistoryKeyFor(viewportKey,
                m_renderingTargets ? target : TextureViewHandle.Invalid, scene.Serial,
                viewport.X, viewport.Y),

            // The camera entity the view is drawn from: when the scene's pick moves to another
            // (a switch in a game, a cut in a sequence), the view's history starts fresh.
            CameraKey = cameraEntity.IsAssigned
                ? ((((ulong)cameraEntity.Generation << 32) | cameraEntity.Index) + 1)
                : 0,
            TargetTexture = state.Texture,
            TargetCurrentState = state.CurrentState,
            TargetFinalState = state.FinalState,
            TargetAlternateView = state.AlternateView,
            EncodedBlending = encodedBlending,
        };

        // This view's post processing: a sample's debug panel override once touched, else the
        // scene's authored settings (the exposure authored in stops resolved to the tonemap's
        // linear multiplier), under the view's quality level either way.
        settings.Post = ViewPost(scene, viewportKey);

        // An editor viewport's show flags: ephemeral per view overrides that strip effects for
        // editing clarity, layered ON TOP of the resolved settings and never written back.
        if (postOverride != null)
        {
            ViewPostOverride over = postOverride.Value;
            ScenePost.ApplyOverride(ref settings.Post, over);
            settings.FrustumCull = !over.DisableCulling;
        }

        // The editor's debug view: a pass through selection, validated per view at declare
        // time, so an unknown resource name simply shows the final image.
        if (debugView != null)
        {
            settings.Debug = debugView;
        }

        // The motion vector requirement settles AFTER the overrides. The reflection temporal
        // flag is frame global, which is why it is resolved here rather than in the resolve.
        settings.Post.NeedsMotion = ScenePost.NeedsMotion(settings.Post, m_ssrParams.Temporal);

        // The scene pass's multisampling: the AUTHORED intent snapped to what the device does.
        // The supported set is NOT one through the ceiling, the web backend supporting only one
        // and four and never two, so this clamps to the ceiling and then snaps DOWN to the
        // nearest supported count. An unsupported count reaching texture or pipeline creation
        // aborts the device, so it is the snap rather than the clamp that keeps a request for
        // two from taking the web down.
        uint samples = settings.Post.MsaaSamples;
        if (samples < 1)
        {
            samples = 1;
        }

        if (samples > m_maxMsaaSamples)
        {
            samples = m_maxMsaaSamples;
        }

        while ((samples > 1) && !m_device.SupportsSampleCount(samples))
        {
            samples >>= 1;
        }

        settings.Post.MsaaSamples = (byte)samples;

        // Binds the view and builds and sorts its draw list.
        using (ProfileScope("Render.AddView"))
        {
            // EVERY view of a scene draws that scene's own list, which is the physics and
            // navigation debugging a play session shows. A KEYED view ADDITIONALLY draws its
            // own list, the editor's grid and selection gizmos, which never appears in another
            // view of the same scene. Either may be null when nothing was drawn this frame,
            // and the debug pass checks.
            // A target camera's view (a minimap, a monitor) is the game's picture, not a debug
            // view: the scene's debug lines stay out of it.
            object? sceneDebug = null;
            if (!m_renderingTargets && m_debugScenes.TryGetValue(scene, out DebugDraw? debug))
            {
                sceneDebug = debug;
            }

            object? viewDebug = null;
            if ((viewportKey != null)
                && m_debugViews.TryGetValue(viewportKey, out DebugDraw? keyed))
            {
                viewDebug = keyed;
            }

            RenderView view = m_frame.AddView(snapshot, camera, settings, target, targetFormat,
                width, height, sceneDebug, scene.Key, viewDebug);
            if (m_meshScenesOn
                && m_meshScenes.TryGetValue(scene, out RetainedMeshes? retained))
            {
                view.SetMeshScene(retained.Meshes);
            }
        }
    }

    /// Composes every collected view into the frame's encoder.
    public void EndRendering()
    {
        using (ProfileScope("Render.Compose"))
        {
            if (m_frame != null)
            {
                m_frame.End();

                // The graph's texture inventory, taken while the graph still holds it, since
                // the next begin rebuilds it. The editor's debug view picker reads this copy.
                m_frame.CollectDebugResources(m_debugResourceSnapshot);
            }
        }

        // Immediate mode: the debug lists clear AFTER rendering, so the next frame's drawing
        // starts empty. Also at the end of every host iteration (EndFrame), so a host that
        // renders outside the loop (a tool, a test) still finds them empty.
        ClearDebugLists();
    }

    /// The end of every host iteration, whether or not a frame rendered: a minimised window
    /// renders nothing, so EndRendering alone left the lists growing by every update's grid,
    /// gizmos and wireframes until the window came back with gigabytes of lines to draw.
    public override void EndFrame() => ClearDebugLists();

    /// The previous frame's inventory, COPIED: the caller owns the rows it receives.
    public void GetDebugResources(List<DebugResourceInfo> outResources)
    {
        ArgumentNullException.ThrowIfNull(outResources);

        outResources.Clear();
        foreach (DebugResourceInfo row in m_debugResourceSnapshot)
        {
            outResources.Add(new DebugResourceInfo(row.Name, row.Width, row.Height, row.Samples,
                row.IsDepth));
        }
    }

    // ---- the overlay registries --------------------------------------------------------------

    /// The scene tier: drawn per view inside the compose, after the post stack and before the
    /// debug drawing, matched to views by their scene. Idempotent and NON OWNING.
    public void RegisterOverlay(ISceneOverlay overlay) => m_sceneOverlays.Add(overlay);

    public void UnregisterOverlay(ISceneOverlay overlay) => m_sceneOverlays.Remove(overlay);

    /// The screen tier: window space chrome, drawn once per target after the scene composed.
    public void RegisterOverlay(IScreenOverlay overlay) => m_screenOverlays.Add(overlay);

    public void UnregisterOverlay(IScreenOverlay overlay) => m_screenOverlays.Remove(overlay);

    /// One shared load op pass against the target, which must be in the render target state and
    /// is left there, with every registered source drawing into it in order. The HOST calls
    /// this once per window target, after the scene composed.
    public void RenderOverlays(ICommandEncoder encoder, TextureViewHandle target,
        TextureFormat targetFormat, uint width, uint height, uint frameIndex,
        TextureViewHandle? encodedTarget = null, Rectangle safeArea = default,
        ContentRotation preRotation = ContentRotation.None)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!target.IsValid || (width == 0) || (height == 0) || m_screenOverlays.IsEmpty)
        {
            return;
        }

        if (!m_overlayDsProbed)
        {
            m_overlayDsFormat = StencilFormatProbe.PickStencilFormat(m_device);
            m_overlayDsProbed = true;
        }

        if ((m_overlayDsFormat != TextureFormat.Undefined)
            && (!m_overlayDsTexture.IsValid || (m_overlayDsWidth != width)
                || (m_overlayDsHeight != height)))
        {
            // The device keeps the old one while a frame in flight uses it.
            ReleaseOverlayDepth();

            TextureDesc desc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = m_overlayDsFormat,
                Width = width,
                Height = height,
                Depth = 1,
                Usage = TextureUsage.DepthStencil,
                Label = "screen.overlay.ds",
            };
            Result<TextureHandle> made = m_device.CreateTexture(desc);
            if (made.TryGetValue(out TextureHandle texture))
            {
                m_overlayDsTexture = texture;
                Result<TextureViewHandle> viewMade =
                    m_device.CreateTextureView(texture, new TextureViewDesc());
                if (viewMade.TryGetValue(out TextureViewHandle made2))
                {
                    m_overlayDsView = made2;
                }
                else
                {
                    m_device.DestroyTexture(ref m_overlayDsTexture);
                }
            }

            m_overlayDsWidth = width;
            m_overlayDsHeight = height;
        }

        // Drawn through the target's UNORM view when the host gave one: the overlays blend
        // encoded.
        TextureViewHandle encodedView = encodedTarget ?? TextureViewHandle.Invalid;
        bool encoded = encodedView.IsValid
            && (TextureFormats.SrgbTwin(targetFormat) != TextureFormat.Undefined);
        RenderPassDesc pass = new RenderPassDesc();
        ColorAttachment color = new ColorAttachment
        {
            View = encoded ? encodedView : target,
            LoadOp = LoadOp.Load,
            StoreOp = StoreOp.Store,
        };
        pass.ColorAttachments.Add(color);

        bool haveDs = m_overlayDsView.IsValid;
        if (haveDs)
        {
            // The backend does not transition a pass's attachments itself. The buffer clears
            // fully, so its previous contents are discardable and Undefined is the right
            // source state.
            encoder.TransitionTexture(m_overlayDsTexture, ResourceState.Undefined,
                ResourceState.DepthStencilWrite);

            pass.DepthStencilAttachment = new DepthStencilAttachment
            {
                View = m_overlayDsView,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.DontCare,

                // Stencil then cover expects nought.
                StencilLoadOp = LoadOp.Clear,
                StencilStoreOp = StoreOp.DontCare,
                StencilClearValue = 0,
            };
        }

        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = width,
            Height = height,
            TargetFormat = encoded ? TextureFormats.SrgbTwin(targetFormat) : targetFormat,
            EncodedTarget = encoded,
            DepthStencilFormat = haveDs ? m_overlayDsFormat : TextureFormat.Undefined,
            FrameIndex = frameIndex,
            SafeArea = safeArea,
            PreRotation = preRotation,
        };

        GpuPassTimer timer = OverlayTimer();
        timer.Begin(m_device, encoder, frameIndex, m_framesInFlight);

        // Each overlay's work that needs passes of its own goes first, outside the shared one.
        foreach (IScreenOverlay overlay in m_screenOverlays.Items)
        {
            overlay.PrepareOverlay(encoder, view);
        }

        IRenderPassEncoder? renderPass = encoder.BeginRenderPass(pass);
        if (renderPass != null)
        {
            foreach (IScreenOverlay overlay in m_screenOverlays.Items)
            {
                overlay.Render(renderPass, view);
            }

            renderPass.End();
        }

        timer.End(encoder);
    }

    // ---- bring up ---------------------------------------------------------------------------

    protected override void OnInit()
    {
        // The host settles the pack versus compiler question: a cooked pack in the data root
        // means no compiler is needed, and otherwise it stands one up over the root's Shaders
        // folder with hot reload. Every consumer uses the same host over the same mount.
        if (m_shaderHost.Initialize(m_device, m_dataFileSystem).IsError)
        {
            // Neither a compiler nor a pack, so the renderer stays inert.
            return;
        }

        m_shaders = m_shaderHost.System;

        ShaderFormat format = m_device.PreferredShaderFormat;
        if (m_shaderHost.UsingPack)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"RenderSubsystem: using a cooked shader pack, {m_shaderHost.PackVariantCount} variants");
        }
        else if (format == ShaderFormat.WGSL)
        {
            // The runtime compiler cannot emit this format at all, so every lookup will miss
            // and the scene renders BLACK. Said loudly, because the symptom otherwise looks
            // like a broken scene rather than a missing cook.
            GlobalLogger.Log(LogLevel.Error,
                $"RenderSubsystem: the device wants WGSL and there is no cooked pack. The runtime compiler cannot produce WGSL, so NOTHING will render.");
        }

        m_psoCache = new PipelineStateCache(m_shaders!, m_device);
        m_materialSystem = new MaterialSystem();
        if (m_materialSystem.Initialize(m_device).IsError)
        {
            m_materialSystem.Dispose();
            m_materialSystem = null;
            return;
        }

        m_meshRenderer = new MeshRenderer(m_device, m_shaders!, m_psoCache, m_materialSystem,
            m_framesInFlight);
        if (m_meshRenderer.Initialize().IsError)
        {
            m_meshRenderer.Dispose();
            m_meshRenderer = null;
            return;
        }

        // FIRST, so it takes renderer id nought, which is what render data defaults to.
        m_registry.Register(m_meshRenderer);

        // Sprites register next, taking id one, and share the blended forward pass.
        m_spriteRenderer = new SpriteRenderer(m_device, m_shaders!, m_framesInFlight);
        if (m_spriteRenderer.Initialize().IsOk)
        {
            m_registry.Register(m_spriteRenderer);
        }
        else
        {
            m_spriteRenderer.Dispose();
            m_spriteRenderer = null;
        }

        // Clustered light culling, one compute pass per view.
        m_clusterSystem = new ClusterSystem(m_device, m_shaders!, m_framesInFlight);
        if (m_clusterSystem.Initialize().IsError)
        {
            m_clusterSystem.Dispose();
            m_clusterSystem = null;
        }

        // The forward pass renders linear high range colour; this maps it to the target.
        m_tonemapPass = new TonemapPass(m_device, m_shaders!, m_framesInFlight);
        if (m_tonemapPass.Initialize().IsError)
        {
            m_tonemapPass.Dispose();
            m_tonemapPass = null;
        }

        m_shadowSystem = new ShadowSystem(m_device, m_framesInFlight);

        // STATIC in the port, where the Beef's was an instance method: it has nothing of its own
        // to set up, and the call stays here so the shape of the bring up reads as it did.
        if (ShadowSystem.Initialize().IsError)
        {
            m_shadowSystem.Dispose();
            m_shadowSystem = null;
        }
        else
        {
            m_shadowSystem.SetShaderSystem(m_shaders);

            // A level set before the renderer started (a host's first SetQuality).
            ApplyShadowResolution();
        }

        m_iblSystem = new IBLSystem(m_device, m_shaders!);
        if (m_iblSystem.Initialize().IsError)
        {
            m_iblSystem.Dispose();
            m_iblSystem = null;
        }

        m_probeSystem = new ReflectionProbeSystem(m_device, m_shaders!);

        // Made at the level's size (a host's first SetQuality, before the renderer started).
        m_probeSystem.SetResolution(
            QualityApply.ProbeResolutionFor(m_quality.EnvironmentResolution));
        if (m_probeSystem.Initialize().IsError)
        {
            m_probeSystem.Dispose();
            m_probeSystem = null;
        }

        ApplyEnvironmentResolution();

        // The visible sky, drawn from the environment.
        m_skyPass = new SkyPass(m_device, m_shaders!, m_framesInFlight);
        if (m_skyPass.Initialize().IsError)
        {
            m_skyPass.Dispose();
            m_skyPass = null;
        }

        m_bloomPass = new BloomPass(m_device, m_shaders!);
        if (m_bloomPass.Initialize().IsError)
        {
            m_bloomPass.Dispose();
            m_bloomPass = null;
        }

        m_taaPass = new TaaPass(m_device, m_shaders!);
        if (m_taaPass.Initialize().IsError)
        {
            m_taaPass.Dispose();
            m_taaPass = null;
        }

        m_aoPass = new AoPass(m_device, m_shaders!);
        if (m_aoPass.Initialize().IsError)
        {
            m_aoPass.Dispose();
            m_aoPass = null;
        }

        m_ssrPass = new SsrPass(m_device, m_shaders!);
        if (m_ssrPass.Initialize().IsError)
        {
            m_ssrPass.Dispose();
            m_ssrPass = null;
        }

        m_ssgiPass = new SsgiPass(m_device, m_shaders!);
        if (m_ssgiPass.Initialize().IsError)
        {
            m_ssgiPass.Dispose();
            m_ssgiPass = null;
        }

        // Without the resolve pass multisampling is unavailable whatever the device can do,
        // and every view clamps itself to one sample.
        m_msaaResolvePass = new MsaaResolvePass(m_device, m_shaders!);
        if (m_msaaResolvePass.Initialize().IsError)
        {
            m_msaaResolvePass.Dispose();
            m_msaaResolvePass = null;
        }

        m_maxMsaaSamples = (m_msaaResolvePass != null) ? m_device.MaxColorDepthSampleCount : 1;
        GlobalLogger.Log(LogLevel.Information,
            $"RenderSubsystem: scene pass multisampling resolve={((m_msaaResolvePass != null) ? "ok" : "FAILED")} ceiling={m_maxMsaaSamples}x");

        m_fxaaPass = new FxaaPass(m_device, m_shaders!, m_framesInFlight);
        if (m_fxaaPass.Initialize().IsError)
        {
            m_fxaaPass.Dispose();
            m_fxaaPass = null;
        }

        m_debugBlitPass = new DebugBlitPass(m_device, m_shaders!, m_framesInFlight);
        if (m_debugBlitPass.Initialize().IsError)
        {
            m_debugBlitPass.Dispose();
            m_debugBlitPass = null;
        }

        m_decalPass = new DecalPass(m_device, m_shaders!, m_framesInFlight);
        if (m_decalPass.Initialize().IsError)
        {
            m_decalPass.Dispose();
            m_decalPass = null;
        }

        m_distortionPass = new DistortionPass(m_device, m_shaders!);
        if (m_distortionPass.Initialize().IsError)
        {
            m_distortionPass.Dispose();
            m_distortionPass = null;
        }

        m_debugPass = new DebugDrawPass(m_device, m_shaders!, m_framesInFlight);
        if (m_debugPass.Initialize().IsError)
        {
            m_debugPass.Dispose();
            m_debugPass = null;
        }

        // Auto exposure goes quiet if this fails; the fixed setting still works.
        m_exposurePass = new ExposurePass(m_device, m_shaders!, m_framesInFlight);
        if (m_exposurePass.Initialize().IsError)
        {
            m_exposurePass.Dispose();
            m_exposurePass = null;
        }

        m_frame = new RenderFrame(m_device, m_registry, m_framesInFlight, m_clusterSystem,
            m_tonemapPass, m_shadowSystem, m_iblSystem, m_skyPass, m_bloomPass, m_taaPass,
            m_aoPass, m_fxaaPass, m_exposurePass, m_debugBlitPass);
        if (m_pickSystem != null)
        {
            m_frame.SetPick(m_pickSystem);
        }
    }

    /// Registers as a scene observer, which is how the borrowed providers get cleaned up.
    protected override void OnReady()
    {
        SceneSubsystem? scenes = Manager?.GetSubsystem<SceneSubsystem>();
        scenes?.RegisterObserver(this, SceneLifecycleStage.Destroying);
    }

    protected override void OnShutdown()
    {
        SceneSubsystem? scenes = Manager?.GetSubsystem<SceneSubsystem>();
        scenes?.UnregisterObserver(this);

        // The GPU has to finish before anything it is still reading is freed.
        m_device.WaitIdle();

        // Feeders let go of their scenes' lists; the buffers go before the renderer.
        ForgetMeshScenes();
        ReleaseOverlayDepth();
        ReleaseOverlayTimers();

        // EXPLICITLY ORDERED, as the Beef ordered it rather than leaving it to the field
        // destructors.
        //
        // The frame has to go first, because it holds the per frame bind groups and encoders
        // that still reference descriptor sets the material system owns; freeing those first is
        // what validation catches as a set still in use by a command buffer. Every pass goes
        // before the shader host it borrowed its system from, the mesh renderer before the
        // material system whose instances it holds, and the material system before the pipeline
        // cache.
        m_frame?.Dispose();
        m_frame = null;

        // After the frame, which records through it; its readback buffers go straight to the
        // idle device.
        m_pickSystem?.Dispose();
        m_pickSystem = null;

        m_clusterSystem?.Dispose();
        m_clusterSystem = null;
        m_tonemapPass?.Dispose();
        m_tonemapPass = null;
        m_exposurePass?.Dispose();
        m_exposurePass = null;
        m_shadowSystem?.Dispose();
        m_shadowSystem = null;
        m_skyPass?.Dispose();
        m_skyPass = null;
        m_bloomPass?.Dispose();
        m_bloomPass = null;
        m_taaPass?.Dispose();
        m_taaPass = null;
        m_aoPass?.Dispose();
        m_aoPass = null;
        m_ssrPass?.Dispose();
        m_ssrPass = null;
        m_ssgiPass?.Dispose();
        m_ssgiPass = null;
        m_fxaaPass?.Dispose();
        m_fxaaPass = null;
        m_decalPass?.Dispose();
        m_decalPass = null;
        m_distortionPass?.Dispose();
        m_distortionPass = null;
        m_debugPass?.Dispose();
        m_debugPass = null;
        m_debugBlitPass?.Dispose();
        m_debugBlitPass = null;
        m_msaaResolvePass?.Dispose();
        m_msaaResolvePass = null;
        m_probeSystem?.Dispose();
        m_probeSystem = null;
        m_iblSystem?.Dispose();
        m_iblSystem = null;
        m_spriteRenderer?.Dispose();
        m_spriteRenderer = null;

        m_meshRenderer?.Dispose();
        m_meshRenderer = null;
        m_materialSystem?.Dispose();
        m_materialSystem = null;
        m_psoCache?.Dispose();
        m_psoCache = null;

        // BORROWED from the host, which owns it and frees it in Shutdown.
        m_shaders = null;
        m_shaderHost.Shutdown();

        foreach (ExtractedScene snapshot in m_scenes)
        {
            snapshot.Dispose();
        }

        m_scenes.Clear();
    }

    /// Everything the subsystem made, where the Beef freed its fields in a destructor: the
    /// shutdown path does the ordered teardown, and this is what a host that drops the subsystem
    /// without a manager (a test) calls.
    public void Dispose()
    {
        Shutdown();
        ReleaseOverlayDepth();
        ReleaseOverlayTimers();
        m_shaderHost.Dispose();
    }

    /// The cascades' and the atlas tiles' sizes, from the level's shadows tier.
    private void ApplyShadowResolution()
    {
        if (m_shadowSystem == null)
        {
            return;
        }

        (uint cascade, uint atlasTile) = QualityApply.ShadowResolutionFor(m_quality.Shadows);
        m_shadowSystem.SetResolutions(cascade, atlasTile);
    }

    /// The sky's prefiltered lighting every scene's context bakes at, and the reflection
    /// probes', from the level's environment tier.
    private void ApplyEnvironmentResolution()
    {
        m_iblSystem?.SetPrefilterResolution(
            QualityApply.EnvironmentResolutionFor(m_quality.EnvironmentResolution));
        m_probeSystem?.SetResolution(
            QualityApply.ProbeResolutionFor(m_quality.EnvironmentResolution));
    }

#if DEBUG
    /// A change the feeder missed is a stale mesh: extracts the scene as the item path would and
    /// compares. Said once per scene, the first difference named.
    ///
    /// DEBUG ONLY, as its call site above is: it reads the two fields that live there, and a
    /// Release build has no caller for it.
    private static void CheckMeshScene(Scene scene, RetainedMeshes retained)
    {
        using (ProfileScope("Render.MeshSceneCheck"))
        {
            using ExtractedScene extracted = new ExtractedScene();
            RenderExtract.ExtractSceneInto(scene, extracted);
            uint differing = retained.Feeder.Compare(extracted, out string first);
            if ((differing > 0) && !retained.Warned)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Render: mesh scene of '{scene.Name}' differs from extraction: {differing} meshes; {first}");
                retained.Warned = true;
            }
        }
    }
#endif

    /// Lets every scene's retained meshes go, each feeder letting go of its scene's lists.
    private void ForgetMeshScenes()
    {
        foreach (RetainedMeshes retained in m_meshScenes.Values)
        {
            m_meshRenderer?.ForgetMeshScene(retained.Meshes);
            retained.Dispose();
        }

        m_meshScenes.Clear();
    }

    private void EnsurePickSystem()
    {
        if (m_pickSystem != null)
        {
            return;
        }

        m_pickSystem = new PickSystem(m_device);
        m_frame?.SetPick(m_pickSystem);
    }

    /// Destroys the screen overlay attachment outright rather than retiring it: the device is
    /// idle, or never used it, so nothing is still reading it.
    /// This RenderOverlays call's timer: the frame's next, made when first needed.
    private GpuPassTimer OverlayTimer()
    {
        ulong frame = GlobalProfiler.Current?.CurrentFrameNumber ?? m_frameNumber;
        if (frame != m_overlayTimerFrame)
        {
            m_overlayTimerFrame = frame;
            m_overlayTimersUsed = 0;
        }

        if (m_overlayTimersUsed == m_overlayTimers.Count)
        {
            m_overlayTimers.Add(new GpuPassTimer("gui.screen"));
        }

        return m_overlayTimers[m_overlayTimersUsed++];
    }

    private void ReleaseOverlayTimers()
    {
        foreach (GpuPassTimer timer in m_overlayTimers)
        {
            timer.Dispose();
        }

        m_overlayTimers.Clear();
        m_overlayTimersUsed = 0;
    }

    private void ReleaseOverlayDepth()
    {
        if (m_overlayDsView.IsValid)
        {
            m_device.DestroyTextureView(ref m_overlayDsView);
        }

        if (m_overlayDsTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_overlayDsTexture);
        }
    }

    /// Renders `scene`'s target cameras (a camera with a render texture target) into their
    /// textures, once per scene per frame, before the view that asked: the first view of a
    /// scene in a frame calls it after extraction. Hosts change nothing: the player, the Game
    /// tab and the scene page all get target cameras.
    private void RenderTargetCameras(Scene scene)
    {
        if (m_renderingTargets)
        {
            // A target's own view: its scene is already being handled.
            return;
        }

        if (m_targetScenes.Contains(scene))
        {
            return;
        }

        m_targetScenes.Add(scene);
        RenderExtract.CollectTargetCameras(scene, m_frameNumber, m_targetViews);
        if (m_targetViews.Count == 0)
        {
            return;
        }

        // The views below render no targets of their own.
        m_renderingTargets = true;
        try
        {
            foreach (TargetCameraView view in m_targetViews)
            {
                if (view.Target == null)
                {
                    continue;
                }

                // The factory leaves a render texture shader readable, and so does every render
                // into it, so each render starts and ends there.
                TargetState state = new TargetState(view.Target.GpuTexture,
                    ResourceState.ShaderRead, ResourceState.ShaderRead);

                // No TAA, bloom, AO or SSR: a small second view stays cheap and out of the per
                // view history (exposure and the tonemap stay, so it still displays).
                ViewPostOverride post = new ViewPostOverride
                {
                    DisablePost = true,
                };
                RenderScene(scene, view.Target.View, view.Target.Format, view.Target.Width,
                    view.Target.Height, default, view.Camera, state, post);
            }
        }
        finally
        {
            m_renderingTargets = false;
        }
    }

    /// Empties every debug list: the global, the screen, each scene's and each view's.
    private void ClearDebugLists()
    {
        m_debugGlobal.Clear();
        m_debugScreen.Clear();
        foreach (DebugDraw debug in m_debugScenes.Values)
        {
            debug.Clear();
        }

        foreach (DebugDraw debug in m_debugViews.Values)
        {
            debug.Clear();
        }
    }

    /// The per frame snapshot pool: one per scene rendered, kept alive, and its arena chunks
    /// reused, until the next begin.
    private ExtractedScene AcquireScene()
    {
        if (m_sceneCount == m_scenes.Count)
        {
            m_scenes.Add(new ExtractedScene());
        }

        ExtractedScene snapshot = m_scenes[m_sceneCount++];
        snapshot.Reset();
        return snapshot;
    }

    /// A scene's retained meshes and what keeps them in step with it.
    private sealed class RetainedMeshes : IDisposable
    {
        public RetainedMeshes(Scene scene, ResourceManager? resources)
        {
            Meshes = new MeshScene();
            Feeder = new MeshSceneFeeder(scene, Meshes, resources);
            Resources = resources;
        }

        public MeshScene Meshes { get; }

        public MeshSceneFeeder Feeder { get; }

        /// The feeder's. BORROWED.
        public ResourceManager? Resources { get; set; }

#if DEBUG
        /// Debug: every MeshSceneCheckInterval-th sync is compared with extraction.
        ///
        /// UNDER THE SAME GUARD AS ITS ONLY WRITE, which is the check's call site. Declared
        /// unconditionally it is a field nothing assigns in a Release build, and this tree
        /// compiles warnings as errors, so the configuration does not build at all.
        public uint Syncs;

        /// Debug: a difference is said once per scene.
        public bool Warned;
#endif

        /// The feeder first: it lets go of the scene's lists and borrows the meshes.
        public void Dispose() => Feeder.Dispose();
    }
}
