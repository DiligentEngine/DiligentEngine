using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Screen space reflections: rays marched through the depth buffer to find what each surface
/// reflects, from what the frame has already drawn.
///
/// TWO PASSES. The trace fills a reflection buffer with radiance and a confidence; the resolve
/// then accumulates it against a reprojected history and composites it into the scene. The
/// accumulation is what makes a sparse trace usable: a single frame of it is far too noisy.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. A view's history is
/// reached through a REF into the list's span, where the Beef indexed the list directly.
public sealed class SsrPass : IDisposable
{
    /// Matches the scene's own.
    private const TextureFormat HdrFormat = TextureFormat.RGBA16Float;

    /// How many of the frame's transients the resolve keys on, which the Beef said in
    /// `BindGroupInputs&lt;3&gt;`: the reflection, the velocity and the scene.
    private const int ResolveInputCount = 3;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Per history slot (RenderFrame.HistorySlotFor), grown to however many a frame has.
    private readonly List<ViewHistory> m_views = [];
    private readonly Dictionary<TextureViewHandle, Entry> m_bindGroups = [];

    /// The resolve's groups, one per history view being read, rebuilt when ANY of its inputs
    /// (the reflection, velocity, HDR) is a different view or texture.
    private readonly BindGroupCache m_resolveBindGroups = new BindGroupCache();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;

    private BindGroupLayoutHandle m_resolveLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_resolvePipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_resolvePipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;

    /// Point, for the depth and the reconstruction; linear, for the glossy colour gather.
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private SamplerHandle m_linearSampler = SamplerHandle.Invalid;

    public SsrPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    public unsafe Result Initialize()
    {
        BindGroupLayoutEntry[] traceEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(1, RHI.ShaderStage.Fragment),
        ];

        // The depth is read as DATA through the point sampler, so it is declared unfilterable
        // and that sampler non filtering.
        traceEntries[1].TextureSampleType = TextureSampleType.UnfilterableFloat;
        traceEntries[4].SamplerNonFiltering = true;

        BindGroupLayoutDesc traceLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = traceEntries,
        };

        if (!m_device.CreateBindGroupLayout(traceLayoutDesc).TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = MakePipelineLayout(m_layout, (uint)sizeof(SsrPush));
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
            Label = "ssr.sampler",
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
            Label = "ssr.linear",
        };

        if (!m_device.CreateSampler(linearDesc).TryGetValue(out m_linearSampler))
        {
            return ErrorCode.Unknown;
        }

        if (!CreateTracePipeline())
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry[] resolveEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, RHI.ShaderStage.Fragment),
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
            (uint)sizeof(SsrResolvePush));
        if (!m_resolvePipelineLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateResolvePipeline())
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

    /// Reflects the scene into a fresh transient, and answers it. The scene comes back
    /// unchanged when it cannot run.
    public unsafe RGHandle DeclareSsr(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        RGHandle depth, RGHandle normal, RGHandle material, RGHandle velocity, uint width,
        uint height, int viewportX, int viewportY, uint viewportWidth, uint viewportHeight,
        Float4x4 invProj, Float4x4 proj, SsrParams parameters, uint viewIndex)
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

            if (m_resolvePipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_resolvePipeline);
            }

            _ = CreateTracePipeline();
            _ = CreateResolvePipeline();
            m_pipelineShaderVersion = shaderVersion;

            if (!m_pipeline.IsValid || !m_resolvePipeline.IsValid)
            {
                // A reloaded shader that no longer matches this binary, its push block having
                // grown say, fails to build and the pass silently stops. Say so once per
                // version rather than leaving only the validation noise.
                GlobalLogger.Log(LogLevel.Error,
                    $"Render: the reflection pipelines failed to rebuild after a shader reload, so the pass is off");
            }
        }

        if (!m_pipeline.IsValid || !m_resolvePipeline.IsValid)
        {
            return hdr;
        }

        float fullWidth = width;
        float fullHeight = height;
        Float2 vpMin = new Float2(viewportX / fullWidth, viewportY / fullHeight);
        Float2 vpSize = new Float2(viewportWidth / fullWidth, viewportHeight / fullHeight);

        // The trace: reflected radiance, with a confidence in the fourth channel.
        RGHandle reflection = graph.CreateTransient("ssr.refl",
            new RGTextureDesc(HdrFormat, width, height));

        SsrPush tracePush = new SsrPush
        {
            InvProj = invProj,
            VpMin = vpMin,
            VpSize = vpSize,
            Jitter = Projection.JitterOf(proj),
            ProjXX = proj[0, 0],
            ProjYY = proj[1, 1],
            Thickness = parameters.Thickness,
            Intensity = parameters.Intensity,
            EdgeFade = (parameters.EdgeFade > 1e-4f) ? parameters.EdgeFade : 1e-4f,
            RoughCutoff = parameters.RoughnessCutoff,
            MaxSteps = (parameters.MaxSteps > 1) ? parameters.MaxSteps : 1,
            YSign = m_device.NeedsClipSpaceYFlip ? 1.0f : -1.0f,
            Debug = parameters.Debug,
            Glossy = (parameters.Glossy >= 0.0f) ? parameters.Glossy : 0.0f,
        };

        _ = graph.AddRenderPass("ssr.trace", builder =>
        {
            _ = builder.SetColorTarget(0, reflection, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(hdr);
            _ = builder.ReadTexture(depth);
            _ = builder.ReadTexture(normal);
            _ = builder.ReadTexture(material);
            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(hdr),
                    graph.GetTextureView(depth), graph.GetTextureView(normal),
                    graph.GetTextureView(material),
                    Combine(graph, hdr, depth, normal, material));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_pipeline);
                encoder.SetBindGroup(0, bindGroup);

                SsrPush constants = tracePush;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(SsrPush),
                    &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        ref ViewHistory history = ref CollectionsMarshal.AsSpan(m_views)[(int)viewIndex];
        if (!EnsureHistory(ref history, width, height))
        {
            return hdr;
        }

        uint currentSlot = history.Current;
        uint previousSlot = currentSlot ^ 1;

        RGHandle composited = graph.CreateTransient("ssr.scene",
            new RGTextureDesc(HdrFormat, width, height));

        RGHandle historyPrevious = graph.ImportTarget("ssr.histPrev",
            history.Textures[(int)previousSlot], history.Views[(int)previousSlot],
            ResourceState.ShaderRead, history.States[(int)previousSlot]);
        history.States[(int)previousSlot] = ResourceState.ShaderRead;

        RGHandle historyCurrent = graph.ImportTarget("ssr.histCur",
            history.Textures[(int)currentSlot], history.Views[(int)currentSlot],
            ResourceState.RenderTarget, history.States[(int)currentSlot]);
        history.States[(int)currentSlot] = ResourceState.RenderTarget;

        SsrResolvePush resolvePush = new SsrResolvePush
        {
            VpMin = vpMin,
            VpSize = vpSize,
            TexelSize = new Float2(1.0f / fullWidth, 1.0f / fullHeight),
            BlendFactor = parameters.HistoryBlend,
            HistoryValid = history.Valid ? 1.0f : 0.0f,
            VarianceGamma = parameters.VarianceGamma,
            MotionScale = parameters.MotionScale,
            TemporalOn = parameters.Temporal ? 1 : 0,
            Debug = parameters.Debug,
            GhostReject = parameters.GhostReject,
        };

        TextureViewHandle previousView = history.Views[(int)previousSlot];

        _ = graph.AddRenderPass("ssr.resolve", builder =>
        {
            _ = builder.SetColorTarget(0, composited, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(1, historyCurrent, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(reflection);
            _ = builder.ReadTexture(historyPrevious);
            _ = builder.ReadTexture(velocity);
            _ = builder.ReadTexture(hdr);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupInputs inputs = new BindGroupInputs(ResolveInputCount);
                inputs.Set(0, graph.GetTextureView(reflection),
                    graph.GetTextureGeneration(reflection));
                inputs.Set(1, graph.GetTextureView(velocity),
                    graph.GetTextureGeneration(velocity));
                inputs.Set(2, graph.GetTextureView(hdr), graph.GetTextureGeneration(hdr));
                BindGroupHandle bindGroup = EnsureResolveBindGroup(previousView, inputs);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_resolvePipeline);
                encoder.SetBindGroup(0, bindGroup);

                SsrResolvePush constants = resolvePush;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(SsrResolvePush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        history.Current = previousSlot;
        history.Valid = true;
        return composited;
    }

    public void Dispose() => Shutdown();

    /// Folds four transient generations into one cache key.
    private static ulong Combine(Diligent.RenderGraph.RenderGraph graph, RGHandle first,
        RGHandle second, RGHandle third, RGHandle fourth)
    {
        ulong key = graph.GetTextureGeneration(first);
        key = unchecked((key ^ graph.GetTextureGeneration(second)) * 1099511628211UL);
        key = unchecked((key ^ graph.GetTextureGeneration(third)) * 1099511628211UL);
        key = unchecked((key ^ graph.GetTextureGeneration(fourth)) * 1099511628211UL);
        return key;
    }

    private ulong ShaderVersion() =>
        m_shaders.Version("ssr") + m_shaders.Version("ssr_resolve");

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

    private bool CreateTracePipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("ssr", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("ssr", Shaders.ShaderStage.Fragment,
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
            Layout = m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = "ssr",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return false;
        }

        m_pipeline = pipeline;
        return true;
    }

    private bool CreateResolvePipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("ssr_resolve",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("ssr_resolve",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return false;
        }

        // The composited scene, and the reflection history it becomes.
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
            Label = "ssr_resolve",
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
                Label = "ssr.history",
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

    private BindGroupHandle EnsureBindGroup(TextureViewHandle scene, TextureViewHandle depth,
        TextureViewHandle normal, TextureViewHandle material, ulong generation)
    {
        if (!scene.IsValid || !depth.IsValid || !normal.IsValid || !material.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = scene;
        if (m_bindGroups.TryGetValue(key, out Entry existing))
        {
            if ((existing.Generation == generation) && (existing.Depth == depth)
                && (existing.Normal == normal) && (existing.Material == material)
                && existing.BindGroup.IsValid)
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
            BindGroupEntry.TextureEntry(material),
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

        m_bindGroups[key] = new Entry
        {
            BindGroup = bindGroup,
            Depth = depth,
            Normal = normal,
            Material = material,
            Generation = generation,
        };

        return bindGroup;
    }

    private BindGroupHandle EnsureResolveBindGroup(TextureViewHandle historyPrevious,
        BindGroupInputs inputs)
    {
        if (!historyPrevious.IsValid || !inputs.Complete)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupHandle cached = m_resolveBindGroups.Find(historyPrevious, inputs,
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

        m_resolveBindGroups.Store(historyPrevious, inputs, bindGroup);
        return bindGroup;
    }

    private void Shutdown()
    {
        // Through a copy of each entry, where the Beef destroyed through the iterator's ref: a
        // C# dictionary hands out no ref to a value, and the map is cleared straight after.
        foreach (Entry value in m_bindGroups.Values)
        {
            Entry entry = value;
            if (entry.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref entry.BindGroup);
            }
        }

        m_bindGroups.Clear();

        m_resolveBindGroups.Release(bindGroup =>
        {
            BindGroupHandle group = bindGroup;
            m_device.DestroyBindGroup(ref group);
        });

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

        if (m_resolvePipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_resolvePipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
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
        public TextureViewHandle Material;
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
