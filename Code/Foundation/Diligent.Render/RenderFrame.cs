using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Scenes;

namespace Diligent.Render;

/// The SINGLE per frame driver.
///
/// Not a per view object: beginning resets the shared state, adding a view collects it, and
/// ending sizes the renderers' transients once for the whole frame and composes every view
/// into ONE graph. That is what lets several scenes and views share a frame's state without
/// clobbering each other.
///
/// In FOUR PARTIALS, as the mesh renderer is: the state and configuration here, the depth and
/// shadow recording bodies, the per scene shadow composition, and the per view declaration.
///
/// DISPOSABLE where the Beef had a destructor: it owns the forward pass, the graph and the six
/// capture views.
public sealed partial class RenderFrame : IDisposable
{
    /// Frames a history slot goes unseen before a newcomer may take it.
    public const uint HistoryStaleFrames = 60;

    private readonly RendererRegistry m_registry;
    private readonly ForwardPass m_pass;

    /// ONE graph per frame, composing every view.
    private readonly Diligent.RenderGraph.RenderGraph m_graph;

    private readonly IDevice m_device;

    /// The six persistent capture views, which outlive the graph's execute.
    private readonly RenderView[] m_captureViews = new RenderView[6];

    /// Indexed by history slot (HistorySlotFor).
    private readonly List<Float4x4> m_prevViewProj = [];
    private readonly List<Float4x4> m_curViewProj = [];

    /// The sky's view-projection by history slot (the view's, or an orthographic view's
    /// perspective stand-in: SkyProjection), for its motion vectors.
    private readonly List<Float4x4> m_prevSkyViewProj = [];
    private readonly List<Float4x4> m_curSkyViewProj = [];
    private readonly List<Float2> m_prevJitter = [];
    private readonly List<Float2> m_curJitter = [];

    private readonly List<HistorySlot> m_historySlots = [];

    private readonly List<ResolvedDraw> m_prepassResolved = [];
    private readonly List<ResolvedDraw> m_shadowResolved = [];
    private readonly List<ResolvedDraw> m_pickResolved = [];

    private readonly List<SceneShadowContext> m_sceneShadowPool = [];
    private readonly List<ExtractedScene> m_frameScenes = [];
    private readonly List<MeshScene> m_frameMeshScenes = [];
    private readonly List<int> m_viewSceneIndex = [];
    private readonly List<GpuLocalShadow> m_localShadows = [];
    private readonly List<AtlasDraw> m_realtimeAtlasDraws = [];
    private readonly List<AtlasDraw> m_staticAtlasDraws = [];

    /// The static tiles dirty THIS frame, which are the ones that render.
    private readonly List<AtlasDraw> m_staticRenderDraws = [];

    /// The per tile culled subset, reused.
    private readonly List<DrawItem> m_shadowCullScratch = [];

    /// Per shadow view and cascade (view * ShadowCascades.Count + cascade), the scene's casters
    /// whose shadow can land on what that cascade shades, and their bounds, aligned: what it
    /// draws (after its own frustum cull). Filled as the cascades are declared, read as they
    /// record.
    private readonly List<List<DrawItem>> m_cascadeCasters = [];
    private readonly List<List<Float4>> m_cascadeCasterBounds = [];

    /// The same choice for each shadow view's scene's mesh scene casters: per object index, a
    /// bit per cascade.
    ///
    /// ARRAYS rather than lists, with the live count beside them, because the record context
    /// holds them as  and C# can make no memory over a List. Each is grown and
    /// reused, so a steady frame allocates none.
    private readonly List<byte[]> m_cascadeMeshCasters = [];
    private readonly List<int> m_cascadeMeshCasterCounts = [];

    private readonly List<ViewShadowDebug> m_viewShadowDebug = [];
    private readonly List<ShadowBinding> m_viewShadows = [];

    private readonly RenderViewPool m_views = new RenderViewPool();

    /// The sort's ping pong buffer, reused.
    private readonly List<DrawItem> m_sortScratch = [];

    /// The distinct targets imported this frame, so several views into one target share a
    /// single imported resource.
    private readonly List<TargetImport> m_imported = [];

    /// The pick system's record entry, held so the delegate is not rebuilt per declaration.
    private readonly PickRecordDelegate m_pickRecord;

    // Borrowed systems. Any of them may be absent, and the composition adapts.
    private readonly ClusterSystem? m_clusters;
    private readonly TonemapPass? m_tonemap;
    private readonly ShadowSystem? m_shadows;
    private readonly IBLSystem? m_ibl;
    private readonly SkyPass? m_sky;
    private readonly BloomPass? m_bloom;
    private readonly TaaPass? m_taa;
    private readonly AoPass? m_ao;
    private readonly FxaaPass? m_fxaa;
    private readonly ExposurePass? m_exposurePass;
    private readonly DebugBlitPass? m_debugBlit;
    private DecalPass? m_decalPass;
    private DistortionPass? m_distortion;
    private SsrPass? m_ssr;
    private SsgiPass? m_ssgi;
    private MsaaResolvePass? m_msaaResolve;
    private ReflectionProbeSystem? m_probeSystem;
    private DebugDrawPass? m_debugPass;
    private DebugDraw? m_debugGlobal;
    private DebugDraw? m_debugScreen;
    /// An IReadOnlyList, which is what OverlayRegistry.LiveItems hands out: the Beef's registry
    /// handed out its List itself.
    private IReadOnlyList<ISceneOverlay>? m_sceneOverlays;
    private PickSystem? m_pick;

    private ICommandEncoder? m_encoder;
    private uint m_frameIndex;

    private bool m_ssrEnabled;
    private SsrParams m_ssrParams = new SsrParams();

    /// Round robin: which dirty probe to capture this frame.
    private uint m_probeCaptureCursor;

    /// A stencil capable format for the overlay pass, probed once. Undefined means the device
    /// has none and the pass stays colour only.
    private TextureFormat m_overlayStencilFormat = TextureFormat.Undefined;
    private bool m_overlayStencilProbed;

    private float m_exposure = 1.0f;

    /// The WIND sway's clock: this frame's seconds, and last frame's.
    private float m_timeSeconds;
    private float m_prevTimeSeconds;
    private bool m_fxaaEnabled;
    private float m_fxaaSubpixel = 0.75f;

    /// Sharing the prepass's instance data with the forward, which is on by default. Off
    /// re-fills in the forward, for comparison.
    private bool m_instanceSharing = true;

    /// View frustum culling of the camera draw lists, on by default.
    private bool m_viewCulling = true;

    private AoMode m_aoMode = AoMode.Off;
    private int m_aoDebug;
    private float m_aoStrength = 0.6f;
    private float m_aoRadius = 0.5f;
    private float m_aoIntensity = 1.0f;

    private float m_bloomIntensity = 0.05f;
    private float m_bloomThreshold = 1.0f;
    private float m_bloomKnee = 0.6f;

    private bool m_taaEnabled;
    private float m_taaBlend = 0.97f;
    private float m_taaGamma = 1.25f;

    /// Per pixel of motion a frame (taa.ps.hlsl): the history halves at one over this many
    /// pixels.
    private float m_taaMotionScale = 1.0f / 32.0f;

    private float m_deltaSeconds = 1.0f / 60.0f;

    /// The jitter's phase, advancing once per frame.
    private uint m_jitterIndex;

    /// A MONOTONIC frame counter for the stochastic passes' noise.
    ///
    /// The frame index the host passes in is the ring slot, and feeding that to a trace gives
    /// its noise only as many patterns as there are slots, so the accumulator converges on an
    /// average of those few and stays speckled forever.
    private uint m_noiseFrame;
    private bool m_anyViewTaa;

    /// The profiler's counters of the casters over the frame's views, and the profiler they
    /// were registered against.
    private CounterIdArray m_shadowCounterIds;
    private Profiler? m_shadowCountersProfiler;
    private CounterSumArray m_shadowCasterSums;

    public RenderFrame(IDevice device, RendererRegistry registry, uint framesInFlight,
        ClusterSystem? clusters = null, TonemapPass? tonemap = null, ShadowSystem? shadows = null,
        IBLSystem? ibl = null, SkyPass? sky = null, BloomPass? bloom = null, TaaPass? taa = null,
        AoPass? ao = null, FxaaPass? fxaa = null, ExposurePass? exposure = null,
        DebugBlitPass? debugBlit = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(registry);

        m_device = device;
        m_registry = registry;
        m_pass = new ForwardPass(device, framesInFlight);

        // The graph's deletion ring is as deep as the frames in flight: built with its default
        // (two), a third frame in flight still used a transient the ring had freed.
        m_graph = new Diligent.RenderGraph.RenderGraph(device,
            new RenderGraphConfig((int)System.Math.Max(framesInFlight, 1u)));
        m_clusters = clusters;
        m_tonemap = tonemap;
        m_shadows = shadows;
        m_ibl = ibl;
        m_sky = sky;
        m_bloom = bloom;
        m_taa = taa;
        m_ao = ao;
        m_fxaa = fxaa;
        m_exposurePass = exposure;
        m_debugBlit = debugBlit;
        m_pickRecord = RecordPickIds;

        for (int i = 0; i < 6; i++)
        {
            m_captureViews[i] = new RenderView();
        }
    }

    // ==================== Configuration ====================

    public float TimeSeconds => m_timeSeconds;

    public bool InstanceSharing => m_instanceSharing;

    public bool ViewCulling => m_viewCulling;

    /// The LAST composition's per view shadow state, for the tests and the tools.
    public ReadOnlySpan<ViewShadowDebug> ViewShadowInfo =>
        CollectionsMarshal.AsSpan(m_viewShadowDebug);

    public ReadOnlySpan<GpuLocalShadow> LocalShadowEntries =>
        CollectionsMarshal.AsSpan(m_localShadows);

    public int ViewCount => m_views.ActiveCount;

    /// The frame's graph, for introspection. Valid from the end of a frame until the next
    /// begin rebuilds it.
    public Diligent.RenderGraph.RenderGraph Graph => m_graph;

    /// The frame's own elapsed time, which the eye adaptation advances by.
    public void SetDeltaSeconds(float seconds) => m_deltaSeconds = seconds;

    /// The per frame debug lists: the pass, the GLOBAL one drawn in every view, and the SCREEN
    /// one drawn once over the whole window. A scene's own list rides on each view.
    public void SetDebug(DebugDrawPass? pass, DebugDraw? global, DebugDraw? screen)
    {
        m_debugPass = pass;
        m_debugGlobal = global;
        m_debugScreen = screen;
    }

    /// The scene tier overlay sources, borrowed. Null or empty means no overlay pass.
    public void SetSceneOverlays(IReadOnlyList<ISceneOverlay>? overlays) =>
        m_sceneOverlays = overlays;

    public void SetDecal(DecalPass? pass) => m_decalPass = pass;

    /// The pass that bends the lit image by the view's distortion draws; without one, those
    /// draws are left out.
    public void SetDistortion(DistortionPass? pass) => m_distortion = pass;

    public void SetSsr(SsrPass? pass) => m_ssr = pass;

    public void SetSsgi(SsgiPass? pass) => m_ssgi = pass;

    public void SetMsaaResolve(MsaaResolvePass? pass) => m_msaaResolve = pass;

    public void SetProbes(ReflectionProbeSystem? probes) => m_probeSystem = probes;

    /// GPU picking. Begin retires its readbacks; a view whose settings carry a viewport key
    /// with pending requests declares its pick passes.
    public void SetPick(PickSystem? pick) => m_pick = pick;

    public void SetSsrParams(bool enabled, SsrParams parameters)
    {
        m_ssrEnabled = enabled;
        m_ssrParams = parameters;
    }

    public void SetExposure(float exposure) => m_exposure = exposure;

    /// The frame's time in seconds, which is the application's run clock and the WIND
    /// vertex sway's phase. Set once per frame before the frame begins; last frame's value
    /// rides along for the motion vectors.
    public void SetTime(float seconds)
    {
        m_prevTimeSeconds = m_timeSeconds;
        m_timeSeconds = seconds;
    }

    public void SetBloom(float intensity, float threshold, float knee)
    {
        m_bloomIntensity = intensity;
        m_bloomThreshold = threshold;
        m_bloomKnee = knee;
    }

    public void SetTaa(bool on, float blend, float gamma, float motionScale)
    {
        m_taaEnabled = on;
        m_taaBlend = blend;
        m_taaGamma = gamma;
        m_taaMotionScale = motionScale;
    }

    public void SetAo(AoMode mode, float strength, float radius, float intensity,
        int debugMode = 0)
    {
        m_aoMode = mode;
        m_aoStrength = strength;
        m_aoRadius = radius;
        m_aoIntensity = intensity;
        m_aoDebug = debugMode;
    }

    public void SetFxaa(bool on, float subpixelQuality)
    {
        m_fxaaEnabled = on;
        m_fxaaSubpixel = subpixelQuality;
    }

    public void SetInstanceSharing(bool on) => m_instanceSharing = on;

    public void SetViewCulling(bool on) => m_viewCulling = on;

    /// Last frame's cull totals summed over the active views. Read BEFORE beginning, which
    /// rewinds the pool.
    public void CullStats(out uint culled, out uint total)
    {
        culled = 0;
        total = 0;
        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            culled += m_views.At(i).CulledCount;
            total += m_views.At(i).SceneItemCount;
        }
    }

    /// This scene's shadow caster count, and how many of them are skinned, from the last frame
    /// that built the scene's context. Diagnostics, and what the caster list's tests read.
    public int ShadowCasterCount(ExtractedScene? scene)
    {
        foreach (SceneShadowContext context in m_sceneShadowPool)
        {
            if (ReferenceEquals(context.Scene, scene) && (scene != null))
            {
                return context.Casters.Count;
            }
        }

        return 0;
    }

    /// How many of this scene's casters moved, from the last frame that built its shadow
    /// context: the skinned ones, and while the scene has cached shadows any that moved,
    /// appeared or went since the last frame.
    public int MovingShadowCasterCount(ExtractedScene? scene)
    {
        foreach (SceneShadowContext context in m_sceneShadowPool)
        {
            if (ReferenceEquals(context.Scene, scene) && (scene != null))
            {
                return context.MovingCasters;
            }
        }

        return 0;
    }

    /// The history slot a view keeps its between frame state in (its previous camera and
    /// jitter, the TAA, SSR, SSGI and exposure histories), from its ViewSettings.HistoryKey;
    /// nought is the view's place in this frame's list, `viewIndex`. The same key gets the same
    /// slot every frame, wherever the view falls in the list; a key new to the frame takes a
    /// free slot, the stale one seen longest ago or a new one, and `fresh` says so (reused
    /// state is the last owner's, to be reset). `cameraKey` names the camera the view is drawn
    /// from (nought for none): a known view drawn from another camera than last time is a cut,
    /// and is fresh too.
    public uint HistorySlotFor(ulong historyKey, uint viewIndex, out bool fresh,
        ulong cameraKey = 0)
    {
        fresh = false;

        // An unkeyed view is known by its place in the list, as before keys: a key of its own
        // that no real key (a hash) is expected to meet.
        ulong key = (historyKey != 0) ? historyKey : (0xFFFFFFFF00000000UL | viewIndex);
        uint count = (uint)m_historySlots.Count;
        Span<HistorySlot> slots = CollectionsMarshal.AsSpan(m_historySlots);
        for (uint slot = 0; slot < count; slot++)
        {
            if (slots[(int)slot].Used && (slots[(int)slot].Key == key))
            {
                slots[(int)slot].LastFrame = m_noiseFrame;

                // Another camera than last frame: what the history holds is another shot.
                fresh = slots[(int)slot].CameraKey != cameraKey;
                slots[(int)slot].CameraKey = cameraKey;
                return slot;
            }
        }

        // New to the slots: a free one, else the one seen longest ago once it has gone stale,
        // else a new one. A view drawn only now and then keeps its history between draws, and
        // every view a frame draws has a slot of its own.
        uint pick = count;
        uint oldestAge = HistoryStaleFrames;
        for (uint slot = 0; slot < count; slot++)
        {
            if (!slots[(int)slot].Used)
            {
                pick = slot;
                break;
            }

            uint age = unchecked(m_noiseFrame - slots[(int)slot].LastFrame);
            if (age > oldestAge)
            {
                oldestAge = age;
                pick = slot;
            }
        }

        if (pick == count)
        {
            m_historySlots.Add(default);
        }

        CollectionsMarshal.AsSpan(m_historySlots)[(int)pick] = new HistorySlot
        {
            Key = key,
            CameraKey = cameraKey,
            LastFrame = m_noiseFrame,
            Used = true,
        };

        fresh = true;
        return pick;
    }

    // ==================== The frame ====================

    /// Opens the frame against the caller's encoder, which the caller owns along with the
    /// targets.
    public void Begin(ICommandEncoder encoder, uint frameIndex)
    {
        m_encoder = encoder;
        m_frameIndex = frameIndex;
        m_noiseFrame++;
        m_views.Begin();

        // The motion vectors are consumed only by the temporal antialiasing and the temporal
        // reflections; with neither active the forward skips the per instance previous world
        // lookup, which at scale is a whole scene's worth of work per frame.
        m_pass.SetMotionNeeded(m_taaEnabled
            || ((m_ssr != null) && m_ssrEnabled && m_ssrParams.Temporal));
        m_pass.SetTime(m_timeSeconds, m_prevTimeSeconds);

        m_graph.BeginFrame((int)frameIndex);

        // Retire and decode the completed pick readbacks.
        m_pick?.BeginFrame(frameIndex);
    }

    /// Collects a view over a scene. Its sorted draw list is built NOW; the recording is
    /// deferred to the end, so the transient buffers are sized once for the frame.
    ///
    /// The scene list draws in every view of that scene; the view list draws ONLY here, which
    /// is what keeps a camera preview's chrome out of the main view.
    ///
    /// The two debug lists are OBJECTS where the Beef took `void*`: the renderer never looks
    /// inside them. The scene is named by its key, a value, so a view the pool keeps holds no
    /// scene.
    public RenderView AddView(ExtractedScene? scene, ViewCamera camera, ViewSettings settings,
        TextureViewHandle target, TextureFormat targetFormat, uint width, uint height,
        object? debugScene = null, SceneKey sceneKey = default, object? debugView = null)
    {
        RenderView view = m_views.Acquire();
        view.Bind(scene, camera, settings, target, targetFormat, width, height);
        view.SetDebugScene(debugScene);
        view.SetDebugView(debugView);
        view.SetSceneKey(sceneKey);
        view.BuildDrawList(m_sortScratch, m_viewCulling && settings.FrustumCull);
        return view;
    }

    /// The frame's graph texture inventory, deduplicated by name, for a debug view's picker.
    /// Valid from the end of a frame until the next begin rebuilds the graph.
    public void CollectDebugResources(List<DebugResourceInfo> outResources)
    {
        ArgumentNullException.ThrowIfNull(outResources);

        outResources.Clear();

        foreach (RenderGraphResource? resource in m_graph.Resources)
        {
            // TRANSIENTS ONLY. A view's imported colour target is the blit's own write target,
            // and reading it would deadlock the layout tracking; a persistent registration
            // carries no description, so there are no dimensions to sample by. Both would list
            // as nothing at all otherwise.
            if (resource == null)
            {
                continue;
            }

            if ((resource.ResourceType != RGResourceType.Texture)
                || (resource.Lifetime != RGResourceLifetime.Transient))
            {
                continue;
            }

            if ((resource.TextureDesc.Width == 0) || (resource.TextureDesc.Height == 0))
            {
                continue;
            }

            // The names repeat per view, every view declaring its own depth, and the picker
            // wants the SET of them; the blit resolves per view at declare time anyway.
            bool seen = false;
            foreach (DebugResourceInfo row in outResources)
            {
                if (row.Name == resource.Name)
                {
                    seen = true;
                    break;
                }
            }

            if (seen)
            {
                continue;
            }

            outResources.Add(new DebugResourceInfo(resource.Name, resource.TextureDesc.Width,
                resource.TextureDesc.Height, (byte)resource.TextureDesc.SampleCount,
                TextureFormats.IsDepthFormat(resource.TextureDesc.Format)));
        }
    }

    public void Dispose()
    {
        m_pass.Dispose();
        m_graph.Dispose();
    }

    private struct HistorySlot
    {
        public ulong Key;

        /// The camera the view was last drawn from.
        public ulong CameraKey;

        /// The noise frame a view last took it in.
        public uint LastFrame;
        public bool Used;
    }

    private struct TargetImport
    {
        public TextureViewHandle Target;
        public RGHandle Handle;
        public uint Width;
        public uint Height;
        public TextureFormat Format;
    }

    [InlineArray(1 + ShadowCascades.Count)]
    private struct CounterIdArray
    {
        private uint m_element;
    }

    [InlineArray(1 + ShadowCascades.Count)]
    private struct CounterSumArray
    {
        private double m_element;
    }
}
