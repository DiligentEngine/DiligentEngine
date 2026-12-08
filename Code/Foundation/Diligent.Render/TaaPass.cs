using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Temporal antialiasing: this frame's jittered image blended with the accumulated history,
/// reprojected through the motion vectors.
///
/// Each view keeps a PING PONG pair of history targets: the resolve reads one and writes the
/// other, because a target cannot be both at once.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. A view's history is
/// reached through a REF into the list's span, where the Beef indexed the list directly: a C#
/// list's indexer hands back a copy of a struct, so a write through it would be lost.
public sealed class TaaPass : IDisposable
{
    public const TextureFormat HistoryFormat = TextureFormat.RGBA16Float;

    /// How many of the frame's transients the resolve keys on, which the Beef said in
    /// `BindGroupInputs&lt;3&gt;`: the jittered colour, the motion and the depth.
    private const int InputCount = 3;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Per history slot (RenderFrame.HistorySlotFor), grown to however many a frame has.
    private readonly List<ViewHistory> m_views = [];

    /// One bind group per history view being READ, rebuilt when ANY of the frame's transient
    /// inputs (the jittered colour, motion, depth) is a different view or texture.
    private readonly BindGroupCache m_bindGroups = new BindGroupCache();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;

    private SamplerHandle m_pointSampler = SamplerHandle.Invalid;
    private SamplerHandle m_linearSampler = SamplerHandle.Invalid;

    public TaaPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    public static TextureFormat Format => HistoryFormat;

    public unsafe Result Initialize()
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(1, RHI.ShaderStage.Fragment),
        ];

        // The depth is read through the POINT sampler only, and a depth format may not be
        // declared filterable. One backend ignores the annotation; another rejects the pair.
        entries[3].TextureSampleType = TextureSampleType.UnfilterableFloat;
        entries[4].SamplerNonFiltering = true;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_layout];
        PushConstantRange[] pushRanges =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)sizeof(TaaPush),
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushRanges,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        if (!MakeSampler(FilterMode.Nearest).TryGetValue(out m_pointSampler))
        {
            return ErrorCode.Unknown;
        }

        if (!MakeSampler(FilterMode.Linear).TryGetValue(out m_linearSampler))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = MakePipeline();
        if (!m_pipeline.IsValid)
        {
            return ErrorCode.Unknown;
        }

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

    /// Resolves one view: reads this frame's jittered image, the previous history, the motion
    /// and the depth; writes the resolved image and the next frame's history.
    ///
    /// The input comes back unchanged when the view cannot be resolved, so the frame carries
    /// on with an aliased image rather than a missing one.
    public unsafe RGHandle DeclareTaa(Diligent.RenderGraph.RenderGraph graph, RGHandle current,
        RGHandle motion, RGHandle depth, uint viewIndex, uint width, uint height, int viewportX,
        int viewportY, uint viewportWidth, uint viewportHeight, float blendFactor,
        float varianceGamma, float motionScale, float nearPlane, float farPlane,
        bool orthographic)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((width == 0) || (height == 0))
        {
            return current;
        }

        while (m_views.Count <= (int)viewIndex)
        {
            // One per history slot, however many.
            m_views.Add(default);
        }

        ulong shaderVersion = m_shaders.Version("taa");
        if (shaderVersion != m_pipelineShaderVersion)
        {
            if (m_pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_pipeline);
            }

            m_pipeline = MakePipeline();
            m_pipelineShaderVersion = shaderVersion;
        }

        if (!m_pipeline.IsValid)
        {
            return current;
        }

        ref ViewHistory history = ref CollectionsMarshal.AsSpan(m_views)[(int)viewIndex];
        if (!EnsureHistory(ref history, width, height))
        {
            return current;
        }

        uint currentSlot = history.Current;
        uint previousSlot = currentSlot ^ 1;

        RGHandle resolved = graph.CreateTransient("taa.resolved",
            new RGTextureDesc(HistoryFormat, width, height));

        RGHandle historyPrevious = graph.ImportTarget("taa.histPrev",
            history.Textures[(int)previousSlot], history.Views[(int)previousSlot],
            ResourceState.ShaderRead, history.States[(int)previousSlot]);
        history.States[(int)previousSlot] = ResourceState.ShaderRead;

        RGHandle historyCurrent = graph.ImportTarget("taa.histCur",
            history.Textures[(int)currentSlot], history.Views[(int)currentSlot],
            ResourceState.RenderTarget, history.States[(int)currentSlot]);
        history.States[(int)currentSlot] = ResourceState.RenderTarget;

        TaaPush push = new TaaPush
        {
            TexelSize = new Float2(1.0f / width, 1.0f / height),
            BlendFactor = blendFactor,
            HistoryValid = history.Valid ? 1.0f : 0.0f,
            VarianceGamma = varianceGamma,
            MotionScale = motionScale,
            NearPlane = nearPlane,
            FarPlane = (farPlane > nearPlane) ? farPlane : 1000.0f,
            Orthographic = orthographic ? 1 : 0,
            VpMin = new Float2((float)viewportX / width, (float)viewportY / height),
            VpSize = new Float2(
                (float)((viewportWidth == 0) ? width : viewportWidth) / width,
                (float)((viewportHeight == 0) ? height : viewportHeight) / height),
        };

        TextureViewHandle previousView = history.Views[(int)previousSlot];

        _ = graph.AddRenderPass("taa", builder =>
        {
            _ = builder.SetColorTarget(0, resolved, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(1, historyCurrent, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);

            _ = builder.ReadTexture(current);

            // Last frame's history, which orders this after whatever wrote it.
            _ = builder.ReadTexture(historyPrevious);
            _ = builder.ReadTexture(motion);
            _ = builder.ReadTexture(depth);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupInputs inputs = new BindGroupInputs(InputCount);
                inputs.Set(0, graph.GetTextureView(current),
                    graph.GetTextureGeneration(current));
                inputs.Set(1, graph.GetTextureView(motion),
                    graph.GetTextureGeneration(motion));
                inputs.Set(2, graph.GetTextureView(depth), graph.GetTextureGeneration(depth));
                BindGroupHandle bindGroup = EnsureBindGroup(previousView, inputs);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_pipeline);
                encoder.SetBindGroup(0, bindGroup);

                TaaPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(TaaPush),
                    &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        // What was written this frame is what the next one reads.
        history.Current = previousSlot;
        history.Valid = true;
        return resolved;
    }

    public void Dispose() => Shutdown();

    private Result<SamplerHandle> MakeSampler(FilterMode filter)
    {
        SamplerDesc desc = new SamplerDesc
        {
            MinFilter = filter,
            MagFilter = filter,
            MipmapFilter = (filter == FilterMode.Nearest)
                ? MipmapFilterMode.Nearest : MipmapFilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
        };

        if (!m_device.CreateSampler(desc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        return sampler;
    }

    /// A view's pair of history targets, recreated when the size changes.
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
            // rgb is the accumulated colour; alpha is NOT colour: it holds the previous frame's
            // linear view depth, which taa.ps reads back for the disocclusion test (a texture
            // channel rather than a second depth ping pong; nothing downstream reads it).
            TextureDesc textureDesc = new TextureDesc
            {
                Format = HistoryFormat,
                Width = width,
                Height = height,
                Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
                Label = "taa.history",
            };

            if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
            {
                DestroyHistory(ref history);
                return false;
            }

            history.Textures[i] = texture;

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = HistoryFormat,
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

        // The size changed, so what was accumulated describes a different image.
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

    private RenderPipelineHandle MakePipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("taa", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("taa", Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        // The resolved image and the history it becomes, written in one pass.
        ColorTargetState[] targets =
        [
            new ColorTargetState { Format = HistoryFormat },
            new ColorTargetState { Format = HistoryFormat },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = "taa",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private BindGroupHandle EnsureBindGroup(TextureViewHandle historyPrevious,
        BindGroupInputs inputs)
    {
        if (!historyPrevious.IsValid || !inputs.Complete)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupHandle cached = m_bindGroups.Find(historyPrevious, inputs,
            out BindGroupHandle stale);
        if (cached.IsValid)
        {
            return cached;
        }

        if (stale.IsValid)
        {
            // The device keeps it while a frame in flight uses it.
            m_device.DestroyBindGroup(ref stale);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(inputs.View(0)),
            BindGroupEntry.TextureEntry(historyPrevious),
            BindGroupEntry.TextureEntry(inputs.View(1)),
            BindGroupEntry.TextureEntry(inputs.View(2)),
            BindGroupEntry.SamplerEntry(m_pointSampler),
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

        m_bindGroups.Store(historyPrevious, inputs, bindGroup);
        return bindGroup;
    }

    private void Shutdown()
    {
        m_bindGroups.Release(bindGroup =>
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

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_pointSampler.IsValid)
        {
            m_device.DestroySampler(ref m_pointSampler);
        }

        if (m_linearSampler.IsValid)
        {
            m_device.DestroySampler(ref m_linearSampler);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    /// One view's pair, and which of them is next to be written.
    private struct ViewHistory
    {
        public TexturePair Textures;
        public ViewPair Views;
        public StatePair States;
        public uint Width;
        public uint Height;
        public uint Current;

        /// False until something has been accumulated, and again after a resize.
        public bool Valid;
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
