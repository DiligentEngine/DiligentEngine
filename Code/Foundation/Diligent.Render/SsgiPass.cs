using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Screen space global illumination: the reflections' DIFFUSE twin.
///
/// A few cosine weighted hemisphere rays per pixel are marched against the depth buffer, and
/// the lit scene is gathered at each hit as one bounce of radiance. The result is accumulated
/// against a reprojected history and composited into the scene. The forward already lit every
/// surface with the sky's ambient as if nothing stood in the way; a ray that hits geometry
/// finds what really is in that direction, so the composite swaps the sky light for the bounce
/// there: out = hdr + albedo * (bounce - hitShare * skyRadiance) * intensity, skyRadiance being
/// the pixel's own ambient (the scene's SH sky over its normal, plus the flat fill). The bounce
/// is tinted by the G-buffer's diffuse albedo, and occluded corners darken instead of lifting.
/// (A unit albedo, purely additive composite washed colours out and erased contact shadows,
/// counting the sky twice.)
///
/// FOUR PASSES. The gather source is prefiltered to a quarter of the resolution first, which
/// is the structural fix for fireflies: every tap the trace takes is already a mean of some
/// sixteen pixels, so the variance dies at its source rather than being chased afterwards.
/// The trace then fills a bounce buffer, a depth aware blur has neighbours share their hits,
/// and the resolve accumulates and composites. At one to four rays the raw estimate cannot
/// converge on its own, so both the spatial and the temporal step are load bearing.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. A view's history is
/// reached through a REF into the list's span, where the Beef indexed the list directly.
public sealed class SsgiPass : IDisposable
{
    /// Matches the scene's own.
    private const TextureFormat HdrFormat = TextureFormat.RGBA16Float;

    /// How many textures the resolve keys on, which the Beef said in
    /// `BindGroupInputs&lt;5&gt;`: the bounce, velocity, scene, albedo and normal, with the SH
    /// sky buffer beside them.
    private const int ResolveInputCount = 5;

    private static readonly string[] DenoiseNames =
        ["ssgi.denoise1", "ssgi.denoise2", "ssgi.denoise3", "ssgi.denoise4"];

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Per history slot (RenderFrame.HistorySlotFor), grown to however many a frame has.
    private readonly List<ViewHistory> m_views = [];
    private readonly Dictionary<TextureViewHandle, Entry> m_bindGroups = [];
    private readonly Dictionary<TextureViewHandle, DownEntry> m_downBindGroups = [];
    private readonly Dictionary<TextureViewHandle, BlurEntry> m_blurBindGroups = [];

    /// The resolve's groups, one per history view being read, rebuilt when ANY of its inputs
    /// (the filtered bounce, velocity, HDR, albedo, normal, and the SH sky with its context's
    /// generation) is a different one.
    private readonly BindGroupCache m_resolveBindGroups = new BindGroupCache();

    /// The composite's groups, kept apart from the accumulate's: the two read the same history
    /// views a frame apart from different inputs, and in one cache each would evict the other
    /// every frame.
    private readonly BindGroupCache m_compositeBindGroups = new BindGroupCache();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;

    private BindGroupLayoutHandle m_downLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_downPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_downPipeline = RenderPipelineHandle.Invalid;

    private BindGroupLayoutHandle m_blurLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_blurPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_blurPipeline = RenderPipelineHandle.Invalid;

    private BindGroupLayoutHandle m_resolveLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_resolvePipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_resolvePipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;

    /// Point, for the depth and the reconstruction; linear, for the radiance gather.
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private SamplerHandle m_linearSampler = SamplerHandle.Invalid;

    private ulong m_bindGroupsBuilt;

    /// Bound in the SH slot when a scene has no SH sky: the composite then never reads it (its
    /// dimmer is nought), so its contents do not matter.
    private BufferHandle m_dummyShBuffer = BufferHandle.Invalid;

    public SsgiPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    /// Bind groups built so far: a frame whose inputs all came back builds none, so a count
    /// that keeps climbing on a still view is a cache throwing groups away.
    public ulong BindGroupsBuilt => m_bindGroupsBuilt;

    /// The scene's SH9 irradiance: nine float4s.
    private static unsafe ulong ShBytes => (ulong)sizeof(Float4) * 9;

    public unsafe Result Initialize()
    {
        BindGroupLayoutEntry[] traceEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(1, RHI.ShaderStage.Fragment),
        ];

        // The depth is read as DATA through the point sampler, so it is declared unfilterable
        // and that sampler non filtering.
        traceEntries[1].TextureSampleType = TextureSampleType.UnfilterableFloat;
        traceEntries[3].SamplerNonFiltering = true;

        BindGroupLayoutDesc traceLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = traceEntries,
        };

        if (!m_device.CreateBindGroupLayout(traceLayoutDesc).TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = MakePipelineLayout(m_layout, (uint)sizeof(SsgiPush));
        if (!m_pipelineLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc pointDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "ssgi.sampler",
        };

        if (!m_device.CreateSampler(pointDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc linearDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "ssgi.linear",
        };

        if (!m_device.CreateSampler(linearDesc).TryGetValue(out m_linearSampler))
        {
            return ErrorCode.Unknown;
        }

        if (!CreateTracePipeline())
        {
            return ErrorCode.Unknown;
        }

        // The radiance prefilter: the full resolution scene through a linear sampler.
        BindGroupLayoutEntry[] downEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc downLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = downEntries,
        };

        if (!m_device.CreateBindGroupLayout(downLayoutDesc).TryGetValue(out m_downLayout))
        {
            return ErrorCode.Unknown;
        }

        m_downPipelineLayout = MakePipelineLayout(m_downLayout, (uint)sizeof(SsgiDownPush));
        if (!m_downPipelineLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateDownPipeline())
        {
            return ErrorCode.Unknown;
        }

        // The spatial denoise: the raw bounce and the depth, both read as data.
        BindGroupLayoutEntry[] blurEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        blurEntries[1].TextureSampleType = TextureSampleType.UnfilterableFloat;
        blurEntries[2].SamplerNonFiltering = true;

        BindGroupLayoutDesc blurLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = blurEntries,
        };

        if (!m_device.CreateBindGroupLayout(blurLayoutDesc).TryGetValue(out m_blurLayout))
        {
            return ErrorCode.Unknown;
        }

        m_blurPipelineLayout = MakePipelineLayout(m_blurLayout, (uint)sizeof(SsgiBlurPush));
        if (!m_blurPipelineLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateBlurPipeline())
        {
            return ErrorCode.Unknown;
        }

        // The resolve: the bounce, its history, the velocity, the scene, the albedo, the normal
        // and the scene's SH sky.
        BindGroupLayoutEntry[] resolveEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(4, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(5, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.StorageBuffer(6, RHI.ShaderStage.Fragment, true,
                (uint)sizeof(Float4)),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(1, RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc resolveLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = resolveEntries,
        };

        if (!m_device.CreateBindGroupLayout(resolveLayoutDesc).TryGetValue(out m_resolveLayout))
        {
            return ErrorCode.Unknown;
        }

        m_resolvePipelineLayout = MakePipelineLayout(m_resolveLayout,
            (uint)sizeof(SsgiResolvePush));
        if (!m_resolvePipelineLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateResolvePipeline())
        {
            return ErrorCode.Unknown;
        }

        BufferDesc shDesc = new BufferDesc
        {
            Size = ShBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "ssgi.dummySH",
        };

        if (!m_device.CreateBuffer(shDesc).TryGetValue(out m_dummyShBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineShaderVersion = ShaderVersion();
        return Result.Ok;
    }

    /// Forgets history slot `slot`'s accumulated state, the frame having handed the slot to
    /// another view (RenderFrame.HistorySlotFor): its next frame starts fresh rather than
    /// blending in what the slot's previous view saw.
    public void InvalidateHistory(uint slot)
    {
        if (slot < (uint)m_views.Count)
        {
            CollectionsMarshal.AsSpan(m_views)[(int)slot].Valid = false;
        }
    }

    /// Bounces the scene into a fresh transient, and answers it. The scene comes back
    /// unchanged when it cannot run.
    public unsafe RGHandle DeclareSsgi(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        RGHandle depth, RGHandle normal, RGHandle velocity, RGHandle albedo, SsgiSky sky,
        uint width, uint height, int viewportX, int viewportY, uint viewportWidth,
        uint viewportHeight, Float4x4 invProj, Float4x4 proj, SsgiParams parameters,
        uint viewIndex, uint frameIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((width == 0) || (height == 0))
        {
            return hdr;
        }

        while (m_views.Count <= (int)viewIndex)
        {
            // One per history slot, however many.
            m_views.Add(default);
        }

        ulong shaderVersion = ShaderVersion();
        if (shaderVersion != m_pipelineShaderVersion)
        {
            if (m_pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_pipeline);
            }

            if (m_downPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_downPipeline);
            }

            if (m_blurPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_blurPipeline);
            }

            if (m_resolvePipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_resolvePipeline);
            }

            _ = CreateTracePipeline();
            _ = CreateDownPipeline();
            _ = CreateBlurPipeline();
            _ = CreateResolvePipeline();
            m_pipelineShaderVersion = shaderVersion;

            if (!m_pipeline.IsValid || !m_downPipeline.IsValid || !m_blurPipeline.IsValid
                || !m_resolvePipeline.IsValid)
            {
                // A reloaded shader that no longer matches this binary, its push block having
                // grown say, fails to build and the pass silently stops. Say so once per
                // version rather than leaving only the validation noise.
                GlobalLogger.Log(LogLevel.Error,
                    $"Render: the bounce pipelines failed to rebuild after a shader reload, so the pass is off");
            }
        }

        if (!m_pipeline.IsValid || !m_downPipeline.IsValid || !m_blurPipeline.IsValid
            || !m_resolvePipeline.IsValid)
        {
            return hdr;
        }

        float fullWidth = width;
        float fullHeight = height;
        Float2 vpMin = new Float2(viewportX / fullWidth, viewportY / fullHeight);
        Float2 vpSize = new Float2(viewportWidth / fullWidth, viewportHeight / fullHeight);
        Float2 texelSize = new Float2(1.0f / fullWidth, 1.0f / fullHeight);

        // The prefilter: a quarter resolution box average of the lit scene, which is what the
        // trace gathers from. Every tap is then already a mean of some sixteen pixels, so the
        // fireflies never arise rather than being denoised away afterwards.
        uint quarterWidth = ((width / 4) > 0) ? width / 4 : 1;
        uint quarterHeight = ((height / 4) > 0) ? height / 4 : 1;
        RGHandle sceneQuarter = graph.CreateTransient("ssgi.scene.quarter",
            new RGTextureDesc(HdrFormat, quarterWidth, quarterHeight));

        SsgiDownPush downPush = new SsgiDownPush
        {
            SrcTexelSize = texelSize,
        };

        _ = graph.AddRenderPass("ssgi.down", builder =>
        {
            _ = builder.SetColorTarget(0, sceneQuarter, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(hdr);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureDownBindGroup(graph.GetTextureView(hdr),
                    graph.GetTextureGeneration(hdr));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_downPipeline);
                encoder.SetBindGroup(0, bindGroup);

                SsgiDownPush constants = downPush;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(SsgiDownPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        // The trace: one bounce of radiance, with the hit fraction in the fourth channel.
        RGHandle bounce = graph.CreateTransient("ssgi.raw",
            new RGTextureDesc(HdrFormat, width, height));

        SsgiPush tracePush = new SsgiPush
        {
            InvProj = invProj,
            VpMin = vpMin,
            VpSize = vpSize,
            Jitter = Projection.JitterOf(proj),
            ProjXX = proj[0, 0],
            ProjYY = proj[1, 1],
            Thickness = (parameters.Thickness > 1e-3f) ? parameters.Thickness : 1e-3f,
            Radius = (parameters.Radius > 1e-2f) ? parameters.Radius : 1e-2f,
            MaxSteps = (parameters.MaxSteps > 1) ? parameters.MaxSteps : 1,
            RayCount = Clamp(parameters.RayCount, 1, 4),
            YSign = m_device.NeedsClipSpaceYFlip ? 1.0f : -1.0f,
            FrameIndex = frameIndex,
            MaxRadiance = (parameters.MaxRadiance > 0.1f) ? parameters.MaxRadiance : 0.1f,
        };

        _ = graph.AddRenderPass("ssgi.trace", builder =>
        {
            _ = builder.SetColorTarget(0, bounce, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(sceneQuarter);
            _ = builder.ReadTexture(depth);
            _ = builder.ReadTexture(normal);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(
                    graph.GetTextureView(sceneQuarter), graph.GetTextureView(depth),
                    graph.GetTextureView(normal),
                    Combine(graph, sceneQuarter, depth, normal));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_pipeline);
                encoder.SetBindGroup(0, bindGroup);

                SsgiPush constants = tracePush;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(SsgiPush),
                    &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        // The spatial denoise: neighbours share their hits, depth aware, before the frames are
        // accumulated (at one to four rays the raw estimate alone cannot converge), and again
        // after it at a widening step (the a-trous passes below).
        SsgiBlurPush blurPush = new SsgiBlurPush
        {
            TexelSize = texelSize,
            DepthSigma = (parameters.DepthSigma > 1e-3f) ? parameters.DepthSigma : 1e-3f,
            InvProj = invProj,
            VpMin = vpMin,
            VpSize = vpSize,
            YSign = m_device.NeedsClipSpaceYFlip ? 1.0f : -1.0f,
        };

        void DeclareBlur(string name, RGHandle source, RGHandle target, float step)
        {
            SsgiBlurPush pushed = blurPush;
            pushed.Step = step;
            _ = graph.AddRenderPass(name, builder =>
            {
                _ = builder.SetColorTarget(0, target, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black);
                _ = builder.ReadTexture(source);
                _ = builder.ReadTexture(depth);
                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                {
                    BindGroupHandle bindGroup = EnsureBlurBindGroup(
                        graph.GetTextureView(source), graph.GetTextureView(depth),
                        graph.GetTextureGeneration(source)
                        ^ unchecked(graph.GetTextureGeneration(depth) * 1099511628211UL));
                    if (!bindGroup.IsValid)
                    {
                        return;
                    }

                    encoder.SetPipeline(m_blurPipeline);
                    encoder.SetBindGroup(0, bindGroup);

                    SsgiBlurPush constants = pushed;
                    encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                        (uint)sizeof(SsgiBlurPush), &constants);
                    encoder.Draw(3, 1, 0, 0);
                });
            });
        }

        RGHandle filtered = graph.CreateTransient("ssgi.filtered",
            new RGTextureDesc(HdrFormat, width, height));
        DeclareBlur("ssgi.blur", bounce, filtered, 1.0f);

        // The resolve: reproject, clip against the neighbourhood, accumulate, then composite.
        ref ViewHistory history = ref CollectionsMarshal.AsSpan(m_views)[(int)viewIndex];
        if (!EnsureHistory(ref history, width, height))
        {
            return hdr;
        }

        uint currentSlot = history.Current;
        uint previousSlot = currentSlot ^ 1;

        RGHandle composited = graph.CreateTransient("ssgi.scene",
            new RGTextureDesc(HdrFormat, width, height));

        RGHandle historyPrevious = graph.ImportTarget("ssgi.histPrev",
            history.Textures[(int)previousSlot], history.Views[(int)previousSlot],
            ResourceState.ShaderRead, history.States[(int)previousSlot]);
        history.States[(int)previousSlot] = ResourceState.ShaderRead;

        RGHandle historyCurrent = graph.ImportTarget("ssgi.histCur",
            history.Textures[(int)currentSlot], history.Views[(int)currentSlot],
            ResourceState.RenderTarget, history.States[(int)currentSlot]);
        history.States[(int)currentSlot] = ResourceState.RenderTarget;

        SsgiResolvePush resolvePush = new SsgiResolvePush
        {
            VpMin = vpMin,
            VpSize = vpSize,
            TexelSize = texelSize,
            BlendFactor = parameters.HistoryBlend,
            HistoryValid = history.Valid ? 1.0f : 0.0f,
            VarianceGamma = parameters.VarianceGamma,
            MotionScale = parameters.MotionScale,
            TemporalOn = parameters.Temporal ? 1 : 0,
            Debug = parameters.Debug,
            Intensity = (parameters.Intensity >= 0.0f) ? parameters.Intensity : 0.0f,
        };

        // The ambient a hit replaces: the camera's world rotation turns the G-buffer's view
        // space normal to world space, where the SH sky is. No SH sky is the flat fill alone,
        // as in the forward.
        for (int row = 0; row < 3; row++)
        {
            resolvePush.ViewToWorld[row] = new Float4(sky.ViewToWorld[row, 0],
                sky.ViewToWorld[row, 1], sky.ViewToWorld[row, 2], 0.0f);
        }

        bool shSky = sky.ShBuffer.IsValid;
        resolvePush.SkyAmbient = sky.Ambient;

        // Nought: no SH sky (the shader's rule).
        resolvePush.ShSkyDimmer = shSky ? sky.IblDiffuse : 0.0f;
        BufferHandle shBuffer = shSky ? sky.ShBuffer : m_dummyShBuffer;
        ulong shGeneration = shSky ? sky.Generation : 0;
        RGHandle shHandle = shSky ? sky.ShHandle : RGHandle.Invalid;

        TextureViewHandle previousView = history.Views[(int)previousSlot];

        // The accumulate writes the history and, when the denoise runs, the accumulated bounce
        // itself (rgb and the hit share) rather than the composite: the a-trous passes smooth
        // that, and the same shader, its accumulate off, composites the result. The history
        // stays unfiltered, so the denoise never feeds back into it.
        uint denoisePasses = (parameters.Temporal && (parameters.Debug == 0))
            ? System.Math.Min(parameters.DenoisePasses, 4u) : 0u;
        RGHandle accumulated = (denoisePasses > 0)
            ? graph.CreateTransient("ssgi.accum", new RGTextureDesc(HdrFormat, width, height))
            : composited;
        resolvePush.OutputAccum = (denoisePasses > 0) ? 1 : 0;

        _ = graph.AddRenderPass("ssgi.resolve", builder =>
        {
            _ = builder.SetColorTarget(0, accumulated, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(1, historyCurrent, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(filtered);
            _ = builder.ReadTexture(historyPrevious);
            _ = builder.ReadTexture(velocity);
            _ = builder.ReadTexture(hdr);
            _ = builder.ReadTexture(albedo);
            _ = builder.ReadTexture(normal);
            if (shHandle.IsValid)
            {
                _ = builder.ReadBuffer(shHandle);
            }

            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupInputs inputs = new BindGroupInputs(ResolveInputCount);
                inputs.Set(0, graph.GetTextureView(filtered),
                    graph.GetTextureGeneration(filtered));
                inputs.Set(1, graph.GetTextureView(velocity),
                    graph.GetTextureGeneration(velocity));
                inputs.Set(2, graph.GetTextureView(hdr), graph.GetTextureGeneration(hdr));
                inputs.Set(3, graph.GetTextureView(albedo),
                    graph.GetTextureGeneration(albedo));
                inputs.Set(4, graph.GetTextureView(normal),
                    graph.GetTextureGeneration(normal));
                inputs.SetBuffer(shBuffer, shGeneration);
                BindGroupHandle bindGroup = EnsureResolveBindGroup(m_resolveBindGroups,
                    previousView, inputs);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_resolvePipeline);
                encoder.SetBindGroup(0, bindGroup);

                SsgiResolvePush constants = resolvePush;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(SsgiResolvePush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        if (denoisePasses > 0)
        {
            // A-trous: the depth aware gather again, its taps 1, 2, 4 and 8 pixels apart.
            RGHandle source = accumulated;
            for (uint pass = 0; pass < denoisePasses; pass++)
            {
                string name = DenoiseNames[(int)pass];
                RGHandle target = graph.CreateTransient(name,
                    new RGTextureDesc(HdrFormat, width, height));
                DeclareBlur(name, source, target, 1u << (int)pass);
                source = target;
            }

            // The composite: the resolve with its accumulate off reads the smoothed bounce as
            // its current frame. Its history input is bound (this frame's) and unread; its
            // history output is a scratch target.
            SsgiResolvePush compositePush = resolvePush;
            compositePush.TemporalOn = 0;
            compositePush.OutputAccum = 0;
            RGHandle scratch = graph.CreateTransient("ssgi.compositeScratch",
                new RGTextureDesc(HdrFormat, width, height));
            TextureViewHandle currentView = history.Views[(int)currentSlot];
            RGHandle smoothed = source;
            _ = graph.AddRenderPass("ssgi.composite", builder =>
            {
                _ = builder.SetColorTarget(0, composited, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black);
                _ = builder.SetColorTarget(1, scratch, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black);
                _ = builder.ReadTexture(smoothed);
                _ = builder.ReadTexture(historyCurrent);
                _ = builder.ReadTexture(velocity);
                _ = builder.ReadTexture(hdr);
                _ = builder.ReadTexture(albedo);
                _ = builder.ReadTexture(normal);
                if (shHandle.IsValid)
                {
                    _ = builder.ReadBuffer(shHandle);
                }

                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                {
                    BindGroupInputs inputs = new BindGroupInputs(ResolveInputCount);
                    inputs.Set(0, graph.GetTextureView(smoothed),
                        graph.GetTextureGeneration(smoothed));
                    inputs.Set(1, graph.GetTextureView(velocity),
                        graph.GetTextureGeneration(velocity));
                    inputs.Set(2, graph.GetTextureView(hdr), graph.GetTextureGeneration(hdr));
                    inputs.Set(3, graph.GetTextureView(albedo),
                        graph.GetTextureGeneration(albedo));
                    inputs.Set(4, graph.GetTextureView(normal),
                        graph.GetTextureGeneration(normal));
                    inputs.SetBuffer(shBuffer, shGeneration);
                    BindGroupHandle bindGroup = EnsureResolveBindGroup(m_compositeBindGroups,
                        currentView, inputs);
                    if (!bindGroup.IsValid)
                    {
                        return;
                    }

                    encoder.SetPipeline(m_resolvePipeline);
                    encoder.SetBindGroup(0, bindGroup);

                    SsgiResolvePush constants = compositePush;
                    encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                        (uint)sizeof(SsgiResolvePush), &constants);
                    encoder.Draw(3, 1, 0, 0);
                });
            });
        }

        history.Current = previousSlot;
        history.Valid = true;
        return composited;
    }

    public void Dispose() => Shutdown();

    /// Folds three transient generations into one cache key.
    private static ulong Combine(Diligent.RenderGraph.RenderGraph graph, RGHandle first,
        RGHandle second, RGHandle third)
    {
        ulong key = graph.GetTextureGeneration(first);
        key = unchecked((key ^ graph.GetTextureGeneration(second)) * 1099511628211UL);
        key = unchecked((key ^ graph.GetTextureGeneration(third)) * 1099511628211UL);
        return key;
    }

    private ulong ShaderVersion() =>
        m_shaders.Version("ssgi") + m_shaders.Version("ssgi_down")
        + m_shaders.Version("ssgi_blur") + m_shaders.Version("ssgi_resolve");

    private PipelineLayoutHandle MakePipelineLayout(BindGroupLayoutHandle bindGroupLayout,
        uint pushSize)
    {
        BindGroupLayoutHandle[] layouts = [bindGroupLayout];
        PushConstantRange[] pushRanges =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Fragment,
                Offset = 0,
                Size = pushSize,
            },
        ];

        PipelineLayoutDesc desc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushRanges,
        };

        if (!m_device.CreatePipelineLayout(desc).TryGetValue(out PipelineLayoutHandle layout))
        {
            return PipelineLayoutHandle.Invalid;
        }

        return layout;
    }

    /// The single target passes all build the same way, differing only in their shader and
    /// their layout.
    private bool CreateSingleTargetPipeline(string name, PipelineLayoutHandle pipelineLayout,
        ref RenderPipelineHandle pipeline)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant(name, Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant(name, Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return false;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = HdrFormat,
            },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = name,
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle created))
        {
            return false;
        }

        pipeline = created;
        return true;
    }

    private bool CreateTracePipeline() =>
        CreateSingleTargetPipeline("ssgi", m_pipelineLayout, ref m_pipeline);

    private bool CreateDownPipeline() =>
        CreateSingleTargetPipeline("ssgi_down", m_downPipelineLayout, ref m_downPipeline);

    private bool CreateBlurPipeline() =>
        CreateSingleTargetPipeline("ssgi_blur", m_blurPipelineLayout, ref m_blurPipeline);

    private bool CreateResolvePipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("ssgi_resolve",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("ssgi_resolve",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return false;
        }

        // The composited scene, and the bounce history it becomes.
        ColorTargetState[] targets =
        [
            new ColorTargetState { Format = HdrFormat },
            new ColorTargetState { Format = HdrFormat },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_resolvePipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = "ssgi_resolve",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return false;
        }

        m_resolvePipeline = pipeline;
        return true;
    }

    private bool EnsureHistory(ref ViewHistory history, uint width, uint height)
    {
        if (history.Textures[0].IsValid && (history.Width == width)
            && (history.Height == height))
        {
            return true;
        }

        DestroyHistory(ref history);

        for (int i = 0; i < 2; i++)
        {
            TextureDesc textureDesc = new TextureDesc
            {
                Format = HdrFormat,
                Width = width,
                Height = height,
                Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
                Label = "ssgi.history",
            };

            if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
            {
                DestroyHistory(ref history);
                return false;
            }

            history.Textures[i] = texture;

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = HdrFormat,
                Dimension = TextureViewDimension.Texture2D,
            };

            if (!m_device.CreateTextureView(texture, viewDesc)
                .TryGetValue(out TextureViewHandle view))
            {
                DestroyHistory(ref history);
                return false;
            }

            history.Views[i] = view;
            history.States[i] = ResourceState.Undefined;
        }

        history.Width = width;
        history.Height = height;
        history.Current = 0;
        history.Valid = false;
        return true;
    }

    private void DestroyHistory(ref ViewHistory history)
    {
        for (int i = 0; i < 2; i++)
        {
            if (history.Views[i].IsValid)
            {
                m_device.DestroyTextureView(ref history.Views[i]);
            }

            if (history.Textures[i].IsValid)
            {
                m_device.DestroyTexture(ref history.Textures[i]);
            }
        }

        history.Width = 0;
        history.Height = 0;
        history.Valid = false;
    }

    private BindGroupHandle EnsureDownBindGroup(TextureViewHandle hdr, ulong generation)
    {
        if (!hdr.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = hdr;
        if (m_downBindGroups.TryGetValue(key, out DownEntry existing))
        {
            if ((existing.Generation == generation) && existing.BindGroup.IsValid)
            {
                return existing.BindGroup;
            }

            if (existing.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref existing.BindGroup);
            }

            _ = m_downBindGroups.Remove(key);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(hdr),
            BindGroupEntry.SamplerEntry(m_linearSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_downLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_bindGroupsBuilt++;

        m_downBindGroups[key] = new DownEntry
        {
            BindGroup = bindGroup,
            Generation = generation,
        };

        return bindGroup;
    }

    private BindGroupHandle EnsureBindGroup(TextureViewHandle scene, TextureViewHandle depth,
        TextureViewHandle normal, ulong generation)
    {
        if (!scene.IsValid || !depth.IsValid || !normal.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = scene;
        if (m_bindGroups.TryGetValue(key, out Entry existing))
        {
            if ((existing.Generation == generation) && (existing.Depth == depth)
                && (existing.Normal == normal) && existing.BindGroup.IsValid)
            {
                return existing.BindGroup;
            }

            if (existing.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref existing.BindGroup);
            }

            _ = m_bindGroups.Remove(key);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(scene),
            BindGroupEntry.TextureEntry(depth),
            BindGroupEntry.TextureEntry(normal),
            BindGroupEntry.SamplerEntry(m_sampler),
            BindGroupEntry.SamplerEntry(m_linearSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_layout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_bindGroupsBuilt++;

        m_bindGroups[key] = new Entry
        {
            BindGroup = bindGroup,
            Depth = depth,
            Normal = normal,
            Generation = generation,
        };

        return bindGroup;
    }

    private BindGroupHandle EnsureBlurBindGroup(TextureViewHandle bounce,
        TextureViewHandle depth, ulong generation)
    {
        if (!bounce.IsValid || !depth.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = bounce;
        if (m_blurBindGroups.TryGetValue(key, out BlurEntry existing))
        {
            if ((existing.Generation == generation) && (existing.Depth == depth)
                && existing.BindGroup.IsValid)
            {
                return existing.BindGroup;
            }

            if (existing.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref existing.BindGroup);
            }

            _ = m_blurBindGroups.Remove(key);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(bounce),
            BindGroupEntry.TextureEntry(depth),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_blurLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_bindGroupsBuilt++;

        m_blurBindGroups[key] = new BlurEntry
        {
            BindGroup = bindGroup,
            Depth = depth,
            Generation = generation,
        };

        return bindGroup;
    }

    private unsafe BindGroupHandle EnsureResolveBindGroup(BindGroupCache cache,
        TextureViewHandle historyPrevious, BindGroupInputs inputs)
    {
        if (!historyPrevious.IsValid || !inputs.Complete)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupHandle cached = cache.Find(historyPrevious, inputs,
            out BindGroupHandle stale);
        if (cached.IsValid)
        {
            return cached;
        }

        if (stale.IsValid)
        {
            m_device.DestroyBindGroup(ref stale);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(inputs.View(0)),
            BindGroupEntry.TextureEntry(historyPrevious),
            BindGroupEntry.TextureEntry(inputs.View(1)),
            BindGroupEntry.TextureEntry(inputs.View(2)),
            BindGroupEntry.TextureEntry(inputs.View(3)),
            BindGroupEntry.TextureEntry(inputs.View(4)),
            BindGroupEntry.BufferEntry(inputs.Buffer, 0, ShBytes),
            BindGroupEntry.SamplerEntry(m_sampler),
            BindGroupEntry.SamplerEntry(m_linearSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_resolveLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_bindGroupsBuilt++;

        cache.Store(historyPrevious, inputs, bindGroup);
        return bindGroup;
    }

    private void Shutdown()
    {
        // Through a copy of each entry, where the Beef destroyed through the iterator's ref: a
        // C# dictionary hands out no ref to a value, and each map is cleared straight after.
        foreach (Entry value in m_bindGroups.Values)
        {
            Entry entry = value;
            if (entry.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref entry.BindGroup);
            }
        }

        m_bindGroups.Clear();

        foreach (DownEntry value in m_downBindGroups.Values)
        {
            DownEntry entry = value;
            if (entry.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref entry.BindGroup);
            }
        }

        m_downBindGroups.Clear();

        foreach (BlurEntry value in m_blurBindGroups.Values)
        {
            BlurEntry entry = value;
            if (entry.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref entry.BindGroup);
            }
        }

        m_blurBindGroups.Clear();

        m_resolveBindGroups.Release(bindGroup =>
        {
            BindGroupHandle group = bindGroup;
            m_device.DestroyBindGroup(ref group);
        });

        m_compositeBindGroups.Release(bindGroup =>
        {
            BindGroupHandle group = bindGroup;
            m_device.DestroyBindGroup(ref group);
        });

        if (m_dummyShBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyShBuffer);
        }

        Span<ViewHistory> histories = CollectionsMarshal.AsSpan(m_views);
        for (int i = 0; i < histories.Length; i++)
        {
            DestroyHistory(ref histories[i]);
        }

        m_views.Clear();

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_downPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_downPipeline);
        }

        if (m_blurPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_blurPipeline);
        }

        if (m_resolvePipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_resolvePipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_downPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_downPipelineLayout);
        }

        if (m_blurPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_blurPipelineLayout);
        }

        if (m_resolvePipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_resolvePipelineLayout);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_linearSampler.IsValid)
        {
            m_device.DestroySampler(ref m_linearSampler);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }

        if (m_downLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_downLayout);
        }

        if (m_blurLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_blurLayout);
        }

        if (m_resolveLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_resolveLayout);
        }
    }

    private struct ViewHistory
    {
        public TexturePair Textures;
        public ViewPair Views;
        public StatePair States;
        public uint Width;
        public uint Height;
        public uint Current;
        public bool Valid;
    }

    private struct Entry
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle Depth;
        public TextureViewHandle Normal;
        public ulong Generation;
    }

    private struct DownEntry
    {
        public BindGroupHandle BindGroup;
        public ulong Generation;
    }

    private struct BlurEntry
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle Depth;
        public ulong Generation;
    }

    [InlineArray(2)]
    private struct TexturePair
    {
        private TextureHandle m_element;
    }

    [InlineArray(2)]
    private struct ViewPair
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(2)]
    private struct StatePair
    {
        private ResourceState m_element;
    }
}
