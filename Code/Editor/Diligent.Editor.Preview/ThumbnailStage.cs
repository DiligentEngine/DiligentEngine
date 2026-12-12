using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Graphics;
using Diligent.Imaging;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;

using ResourceState = Diligent.RHI.ResourceState;
using Diligent.Runtime.Client;
using Diligent.Scenes;

using static Diligent.Core.Math;

namespace Diligent.Editor.Preview;

public enum ThumbnailStageState : byte
{
    /// No job; Update polls the service.
    Idle,

    /// The generator is populating the scene (Pending until its resources resolve).
    Staging,

    /// Staged and framed; the next Render declares the scene view.
    RenderPending,

    /// View declared; the graph renders at EndRendering, after the frame encoder's commands, so the
    /// readback copy waits for the next frame's encoder to be ordered behind it.
    CopyPending,

    /// The copy was submitted on a frame index; retire when the ring revisits it.
    AwaitReadback,
}

/// The GPU half of asset thumbnails: a persistent hidden preview scene plus an offscreen
/// render-and-readback pipeline that turns the ThumbnailService's queued scene jobs into 128x128
/// pixels. The service owns generators, queueing and publication; this stage owns everything GPU:
/// the scene the generators populate, an ortho camera framed from the generator's bounds (eye along
/// (1,1,1), half-extent radius * 1.1, so framing is rotation invariant), a 4x supersampled target
/// box-downscaled to the tile, and a copy-to-buffer readback retired by frame-ring round trip: the
/// copy rides the frame encoder, so it is ordered after the render, and when the same frame index
/// comes around again the submission has retired and the buffer maps without a stall.
///
/// One job is in flight at a time (TakeSceneJob enforces it); a generator whose resources are still
/// resolving returns Pending and is retried each frame under a bounded budget. One per open project,
/// app-owned beside the ThumbnailService; construct after the project's runtime context exists,
/// Shutdown before the render subsystem goes away.
public sealed class ThumbnailStage : IDisposable
{
    /// Render at Supersample * ThumbnailSize and box-downscale, so edges land antialiased without
    /// MSAA machinery.
    public const uint Supersample = 4;

    /// Frames a Pending generator may retry before the job fails; a missing product never resolves
    /// and the negative cache stops the rescheduling loop.
    public const uint MaxStagingFrames = 600;

    private const uint TileSize = ThumbnailService.ThumbnailSize;
    private const uint RenderSize = TileSize * Supersample;

    private readonly IApplicationHost m_host;
    private readonly ThumbnailService m_service;
    private readonly ResourceManager? m_resources;

    /// The stage's own scene group, never simulated.
    private readonly SceneManager m_sceneManager = new SceneManager();

    private readonly SceneSubsystem? m_scenes;
    private readonly RenderSubsystem? m_render;
    private Scene? m_scene;

    // GPU objects, created lazily on the first Render with a live device.
    private IDevice? m_device;
    private TextureHandle m_target = TextureHandle.Invalid;
    private TextureViewHandle m_targetView = TextureViewHandle.Invalid;
    private BufferHandle m_readback = BufferHandle.Invalid;
    private ResourceState m_targetState = ResourceState.Undefined;

    private ThumbnailStageState m_state = ThumbnailStageState.Idle;
    private SceneThumbnailJob m_job;

    /// The shared stage, or a per-job private scene.
    private Scene? m_jobScene;
    private bool m_jobSceneIsPrivate;
    private ThumbnailFraming m_framing = new ThumbnailFraming();
    private uint m_stagingFrames;
    private uint m_submittedIndex;

    /// The ring must leave the submitted slot before the readback retires.
    private bool m_sawOtherIndex;

    /// One-shot wiring-bug warning (see Update).
    private bool m_warnedDisabled;

    public ThumbnailStage(IApplicationHost host, ThumbnailService service,
        ResourceManager? resources)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(service);
        m_host = host;
        m_service = service;
        m_resources = resources;
        m_scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();
        m_render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (m_scenes != null)
        {
            m_scenes.RegisterManager(m_sceneManager);
            m_scene = m_sceneManager.CreateScene("thumbnails.stage");
            m_scene.SetSimulationEnabled(false);
        }
    }

    /// True while a job is staged, rendering, or awaiting readback.
    public bool IsBusy => m_state != ThumbnailStageState.Idle;

    /// An exact integer box downscale (Supersample squared samples per output texel) over
    /// RGBA16Float rows. A float target holds LINEAR values (the tonemap encodes for display once,
    /// wherever the target is shown), so the average is taken in linear light and the result sRGB
    /// encoded to bytes; alpha is coverage and stays linear.
    ///
    /// THE SOURCE IS A SPAN, where the Beef took the mapped pointer: the mapping's own bytes, read
    /// as a span of the rows the stride describes.
    public static void Downscale(ReadOnlySpan<byte> src, uint srcRowBytes, Imaging.Image tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        Span<byte> dst = tile.PixelData;
        const float InvSamples = 1.0f / (Supersample * Supersample);
        for (uint y = 0; y < TileSize; y++)
        {
            for (uint x = 0; x < TileSize; x++)
            {
                float[] sum = [0, 0, 0, 0];
                for (uint sy = 0; sy < Supersample; sy++)
                {
                    int row = (int)(((y * Supersample) + sy) * srcRowBytes)
                        + (int)(x * Supersample * 8);
                    for (uint sx = 0; sx < Supersample; sx++)
                    {
                        ReadOnlySpan<byte> texel = src.Slice(row + (int)(sx * 8), 8);
                        sum[0] += PixelFormats.HalfToFloat(
                            BitConverter.ToUInt16(texel[..2]));
                        sum[1] += PixelFormats.HalfToFloat(
                            BitConverter.ToUInt16(texel[2..4]));
                        sum[2] += PixelFormats.HalfToFloat(
                            BitConverter.ToUInt16(texel[4..6]));
                        sum[3] += PixelFormats.HalfToFloat(
                            BitConverter.ToUInt16(texel[6..8]));
                    }
                }

                int at = (int)(((y * TileSize) + x) * 4);
                for (int c = 0; c < 4; c++)
                {
                    float value = Clamp(sum[c] * InvSamples, 0.0f, 1.0f);
                    dst[at + c] = (byte)((((c == 3) ? value : LinearToSrgb(value)) * 255.0f)
                        + 0.5f);
                }
            }
        }
    }

    /// Main thread, once per frame before rendering: takes and stages the next job.
    public void Update()
    {
        if ((m_scene == null) || (m_render == null) || (m_resources == null))
        {
            // A disabled stage with queued work is a wiring bug (a null resource manager at
            // construction stalled every job, silently, once): say so exactly once.
            if (!m_warnedDisabled && (m_service.QueuedSceneJobs > 0))
            {
                m_warnedDisabled = true;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Thumbnails: stage disabled (scene {m_scene != null} / renderer {m_render != null} / resources {m_resources != null}) with {m_service.QueuedSceneJobs} queued jobs, GPU thumbnails will not generate");
            }

            return;
        }

        if (m_state == ThumbnailStageState.Idle)
        {
            SceneThumbnailJob job = m_service.TakeSceneJob();
            if (job.IsEmpty || (job.Generator == null))
            {
                return;
            }

            m_job = job;
            m_jobSceneIsPrivate = job.Generator.NeedsPrivateScene;
            if (m_jobSceneIsPrivate)
            {
                // Inactive: never manager-ticked; the stage renders and, for prewarm, ticks it by
                // hand.
                m_jobScene = m_sceneManager.CreateScene("thumbnails.job", false);
                m_jobScene.SetSimulationEnabled(false);
            }
            else
            {
                m_jobScene = m_scene;
            }

            m_stagingFrames = 0;
            m_state = ThumbnailStageState.Staging;
        }

        if (m_state == ThumbnailStageState.Staging)
        {
            ThumbnailFraming framing = new ThumbnailFraming();
            switch (m_job.Generator!.Stage(m_job.Id, m_jobScene!, m_resources, ref framing))
            {
                case ThumbnailStageStep.Ready:
                    m_framing = framing;
                    m_framing.Radius = Max(framing.Radius, 0.001f);
                    m_state = ThumbnailStageState.RenderPending;
                    break;
                case ThumbnailStageStep.Failed:
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Thumbnails: {m_job.Id} could not be staged for its thumbnail");
                    FailJob();
                    break;
                case ThumbnailStageStep.WaitingForCook:
                    DeferJob();
                    break;
                case ThumbnailStageStep.Pending:
                    if (++m_stagingFrames > MaxStagingFrames)
                    {
                        GlobalLogger.Log(LogLevel.Warning,
                            $"Thumbnails: stage timed out waiting on resources for {m_job.Id}");
                        FailJob();
                    }

                    break;
                default:
                    break;
            }
        }
    }

    /// Inside the app's scene-render bracket, between BeginRendering and EndRendering on main-window
    /// frames: renders a staged job, encodes its readback, retires a pending readback whose ring slot
    /// came back around.
    public void Render(ref FrameContext frame)
    {
        if (!frame.Valid || (frame.Encoder == null) || (m_render == null) || !m_render.IsReady
            || (m_scene == null))
        {
            return;
        }

        if (m_state == ThumbnailStageState.AwaitReadback)
        {
            // Retire when the device ring has left and returned to the submission's slot: the
            // submission and its copy have then provably completed, so the map cannot stall the
            // frame.
            if (frame.FrameIndex != m_submittedIndex)
            {
                m_sawOtherIndex = true;
                return;
            }

            if (!m_sawOtherIndex)
            {
                return;
            }

            // Map hands back the mapping's address, as the Beef's did; the span over it is the
            // readback buffer's whole size, which is what the copy wrote.
            Span<byte> mapped = Mapped(m_device!, m_readback);
            if (!mapped.IsEmpty)
            {
                Imaging.Image pixels = new Imaging.Image(TileSize, TileSize, PixelFormat.RGBA8);
                Downscale(mapped, RenderSize * 8, pixels);
                m_device!.Unmap(m_readback);
                ReleaseJobScene();
                m_service.AcceptSceneResult(m_job.Id, pixels, true);
                m_job = default;
                m_state = ThumbnailStageState.Idle;
            }
            else
            {
                FailJob();
            }

            return;
        }

        if (m_state == ThumbnailStageState.CopyPending)
        {
            // Last frame's EndRendering executed the graph and left the target in CopySrc; this
            // frame's encoder is ordered after that submission, so the copy sees the finished render.
            BufferTextureCopyRegion region = new BufferTextureCopyRegion();
            region.BytesPerRow = RenderSize * 8;
            region.RowsPerImage = RenderSize;
            region.TextureExtent = new Extent3D(RenderSize, RenderSize, 1);
            frame.Encoder.CopyTextureToBuffer(m_target, m_readback, region);
            m_submittedIndex = frame.FrameIndex;
            m_sawOtherIndex = false;
            m_state = ThumbnailStageState.AwaitReadback;
            return;
        }

        if (m_state != ThumbnailStageState.RenderPending)
        {
            return;
        }

        if (!EnsureGpuObjects())
        {
            // No device yet; retry next frame.
            return;
        }

        // Content that is empty at t=0 (particles) asks for simulation ticks before its one render.
        // Only ever a private scene: sim on for the burst, off again after.
        if ((m_framing.PrewarmSteps > 0) && m_jobSceneIsPrivate)
        {
            m_jobScene!.SetSimulationEnabled(true);
            uint steps = System.Math.Min(m_framing.PrewarmSteps, 600u);
            for (uint i = 0; i < steps; i++)
            {
                m_jobScene.Update(1.0f / 60.0f);
            }

            m_jobScene.SetSimulationEnabled(false);
        }

        // The stage never ticks a simulation otherwise, but transforms must be current for
        // extraction: generators set entity transforms during Stage.
        m_jobScene!.UpdateTransforms();

        // The generator's own view when it has one, else ortho along (1,1,1) aimed at the framing
        // centre, sized from the staged bounds.
        ViewCamera camera = new ViewCamera();
        if (m_framing.HasView)
        {
            camera.View = m_framing.View;
            camera.Projection = m_framing.Projection;
            camera.Position = m_framing.Eye;
            camera.FarZ = m_framing.FarZ;
        }
        else
        {
            Float3 direction = Normalized(new Float3(1.0f, 1.0f, 1.0f));
            float distance = m_framing.Radius * 4.0f;
            float halfExtent = m_framing.Radius * 1.1f;
            Float3 eye = m_framing.Center + (direction * distance);
            camera.View = Float4x4.LookAtRH(eye, m_framing.Center, new Float3(0.0f, 1.0f, 0.0f));
            camera.Projection = Float4x4.OrthographicRH(halfExtent * 2.0f, halfExtent * 2.0f, 0.05f,
                distance + (m_framing.Radius * 4.0f));
            camera.Position = eye;
            camera.FarZ = distance + (m_framing.Radius * 4.0f);
        }

        CameraOverride cameraOverride = new CameraOverride();
        cameraOverride.Camera = camera;

        // Linear (a render view).
        cameraOverride.ClearColor = new Color(0.10f, 0.11f, 0.13f, 1.0f);

        TargetState targetState = new TargetState(m_target, m_targetState, ResourceState.CopySrc);
        m_render.RenderScene(m_jobScene, m_targetView, TextureFormat.RGBA16Float, RenderSize,
            RenderSize, new ViewportRect(0, 0, RenderSize, RenderSize), cameraOverride, targetState);
        m_targetState = ResourceState.CopySrc;
        m_state = ThumbnailStageState.CopyPending;
    }

    /// Drops the GPU objects and the preview scene; Dispose calls it too.
    public void Shutdown()
    {
        if (m_state != ThumbnailStageState.Idle)
        {
            ReleaseJobScene();
        }

        m_job = default;
        m_state = ThumbnailStageState.Idle;

        if (m_device != null)
        {
            // An in-flight readback copy may still reference these.
            m_device.WaitIdle();
            if (m_readback.IsValid)
            {
                m_device.DestroyBuffer(ref m_readback);
            }

            if (m_targetView.IsValid)
            {
                m_device.DestroyTextureView(ref m_targetView);
            }

            if (m_target.IsValid)
            {
                m_device.DestroyTexture(ref m_target);
            }

            m_device = null;
        }

        if ((m_scene != null) && (m_scenes != null))
        {
            m_sceneManager.Clear();
            m_scenes.UnregisterManager(m_sceneManager);
            m_scene = null;
        }
    }

    /// The Beef's destructor called Shutdown; a C# owner of a disposable scene manager says so.
    public void Dispose()
    {
        Shutdown();
        m_sceneManager.Dispose();
    }

    /// The mapped readback buffer as a span of its bytes, empty when the device would not map it.
    private static unsafe Span<byte> Mapped(IDevice device, BufferHandle buffer)
    {
        void* address = device.Map(buffer);
        return (address != null)
            ? new Span<byte>(address, (int)((long)RenderSize * RenderSize * 8))
            : default;
    }

    private bool EnsureGpuObjects()
    {
        if (m_target.IsValid)
        {
            return true;
        }

        if (m_host.Graphics == null)
        {
            return false;
        }

        m_device = m_host.Graphics.Raw;
        if (m_device == null)
        {
            return false;
        }

        TextureDesc desc = new TextureDesc();
        desc.Width = RenderSize;
        desc.Height = RenderSize;
        desc.Format = TextureFormat.RGBA16Float;
        desc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
        if (!m_device.CreateTexture(desc).TryGetValue(out m_target) || !m_target.IsValid)
        {
            m_target = TextureHandle.Invalid;
            return false;
        }

        if (!m_device.CreateTextureView(m_target, new TextureViewDesc())
                .TryGetValue(out m_targetView)
            || !m_targetView.IsValid)
        {
            m_device.DestroyTexture(ref m_target);
            m_target = TextureHandle.Invalid;
            return false;
        }

        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Size = (ulong)RenderSize * RenderSize * 8;
        bufferDesc.Usage = BufferUsage.CopyDst;
        bufferDesc.Memory = MemoryLocation.GpuToCpu;
        if (!m_device.CreateBuffer(bufferDesc).TryGetValue(out m_readback) || !m_readback.IsValid)
        {
            m_device.DestroyTextureView(ref m_targetView);
            m_device.DestroyTexture(ref m_target);
            m_targetView = TextureViewHandle.Invalid;
            m_target = TextureHandle.Invalid;
            m_readback = BufferHandle.Invalid;
            return false;
        }

        m_targetState = ResourceState.Undefined;
        return true;
    }

    /// Unstages and drops the job's scene, destroying a private one. Every job-end path funnels
    /// through here so a private scene can never outlive its job.
    private void ReleaseJobScene()
    {
        if ((m_job.Generator != null) && (m_jobScene != null))
        {
            m_job.Generator.Unstage(m_jobScene);
        }

        if (m_jobSceneIsPrivate && (m_jobScene != null))
        {
            m_sceneManager.DestroyScene(m_jobScene);
        }

        m_jobScene = null;
        m_jobSceneIsPrivate = false;
    }

    private void FailJob()
    {
        ReleaseJobScene();

        // A FAILED RESULT STILL CARRIES AN IMAGE here, an empty one, where the Beef passed null: the
        // service never reads the pixels of a result that failed, and its parameter not being
        // nullable says that the published path always has them.
        m_service.AcceptSceneResult(m_job.Id, new Imaging.Image(), false);
        m_job = default;
        m_state = ThumbnailStageState.Idle;
    }

    /// What the job shows is not cooked yet (the generator asked for it): nothing is drawn or cached,
    /// and the job comes back when the cook finishes.
    private void DeferJob()
    {
        ReleaseJobScene();
        m_service.DeferSceneJob(m_job.Id);
        m_job = default;
        m_state = ThumbnailStageState.Idle;
    }
}
