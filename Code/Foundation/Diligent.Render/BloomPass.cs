using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// The bloom pyramid: what is bright enough to bloom is halved down a chain of targets and
/// then added back up it, which spreads a highlight over a wide radius for the cost of a few
/// small passes rather than one enormous blur.
///
/// The pyramid itself is graph transients; this owns only the pipelines and the sampler.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class BloomPass : IDisposable
{
    public const TextureFormat BloomFormat = TextureFormat.RGBA16Float;
    public const uint MaxLevels = 7;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Keyed by the source view's handle, with the generation beside it: the transients are
    /// pooled and their generations are stable across frames, so this settles rather than
    /// rebuilding every frame; a resize bumps them and it rebuilds once.
    private readonly Dictionary<TextureViewHandle, Entry> m_bindGroups = [];

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_downPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_upPipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public BloomPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    public static TextureFormat Format => BloomFormat;

    public unsafe Result Initialize()
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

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
                Size = (uint)sizeof(BloomPush),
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

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "bloom.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        m_downPipeline = MakePipeline("bloom_ds", false);
        m_upPipeline = MakePipeline("bloom_us", true);
        if (!m_downPipeline.IsValid || !m_upPipeline.IsValid)
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Declares the pyramid for one view's scene image, and answers the accumulated bloom at
    /// half resolution, which the tone map composites.
    ///
    /// An invalid handle means the view is too small to be worth it. `maxLevels` caps the
    /// pyramid's depth (a quality level's budget, 1 to MaxLevels): fewer levels, a tighter glow
    /// for less work.
    public RGHandle DeclareBloom(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        uint viewportWidth, uint viewportHeight, float threshold, float knee, uint maxLevels)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((viewportWidth < 4) || (viewportHeight < 4))
        {
            return RGHandle.Invalid;
        }

        ulong shaderVersion = m_shaders.Version("bloom_ds") + m_shaders.Version("bloom_us");
        if (shaderVersion != m_pipelineShaderVersion)
        {
            if (m_downPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_downPipeline);
            }

            if (m_upPipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_upPipeline);
            }

            m_downPipeline = MakePipeline("bloom_ds", false);
            m_upPipeline = MakePipeline("bloom_us", true);
            m_pipelineShaderVersion = shaderVersion;
        }

        if (!m_downPipeline.IsValid || !m_upPipeline.IsValid)
        {
            return RGHandle.Invalid;
        }

        // Halved until the levels get too small to say anything, capped by the pass and by the
        // view's budget.
        uint cap = System.Math.Clamp(maxLevels, 1u, MaxLevels);
        uint levels = 1;
        uint width = viewportWidth / 2;
        uint height = viewportHeight / 2;
        while ((levels < cap) && (width > 8) && (height > 8))
        {
            levels++;
            width /= 2;
            height /= 2;
        }

        // On the STACK, as the Beef's fixed arrays were: a pyramid a frame is not worth three
        // allocations.
        Span<RGHandle> chain = stackalloc RGHandle[(int)MaxLevels];
        Span<uint> levelWidth = stackalloc uint[(int)MaxLevels];
        Span<uint> levelHeight = stackalloc uint[(int)MaxLevels];

        width = viewportWidth;
        height = viewportHeight;
        for (uint i = 0; i < levels; i++)
        {
            width = System.Math.Max(1u, width / 2);
            height = System.Math.Max(1u, height / 2);
            levelWidth[(int)i] = width;
            levelHeight[(int)i] = height;
            chain[(int)i] = graph.CreateTransient("bloom.mip",
                new RGTextureDesc(BloomFormat, width, height));
        }

        // Down the chain: the scene into the first level, thresholded, then each level into
        // the next.
        for (uint i = 0; i < levels; i++)
        {
            RGHandle source = (i == 0) ? hdr : chain[(int)i - 1];
            uint sourceWidth = (i == 0) ? viewportWidth : levelWidth[(int)i - 1];
            uint sourceHeight = (i == 0) ? viewportHeight : levelHeight[(int)i - 1];

            BloomPush push = new BloomPush
            {
                SrcTexel = new Float2(1.0f / sourceWidth, 1.0f / sourceHeight),
                Threshold = threshold,
                Knee = knee,
                FirstPass = (i == 0) ? 1 : 0,
            };

            RGHandle destination = chain[(int)i];
            uint destinationWidth = levelWidth[(int)i];
            uint destinationHeight = levelHeight[(int)i];

            _ = graph.AddRenderPass("bloom.down", builder =>
            {
                _ = builder.SetColorTarget(0, destination, LoadOp.Clear, StoreOp.Store,
                    ClearColor.Black);
                _ = builder.ReadTexture(source);
                _ = builder.SetViewport(0, 0, destinationWidth, destinationHeight);
                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                    Draw(encoder, graph, source, m_downPipeline, push));
            });
        }

        // And back up it, ADDING each level into the one above: that accumulation is what
        // makes the falloff wide and smooth rather than a stack of separate blurs.
        for (int i = (int)levels - 2; i >= 0; i--)
        {
            RGHandle source = chain[i + 1];
            RGHandle destination = chain[i];

            BloomPush push = new BloomPush
            {
                SrcTexel = new Float2(1.0f / levelWidth[i + 1], 1.0f / levelHeight[i + 1]),
            };

            uint destinationWidth = levelWidth[i];
            uint destinationHeight = levelHeight[i];

            _ = graph.AddRenderPass("bloom.up", builder =>
            {
                // Loaded rather than cleared, because the blend adds to what is there.
                _ = builder.SetColorTarget(0, destination, LoadOp.Load, StoreOp.Store,
                    ClearColor.Black);
                _ = builder.ReadTexture(source);
                _ = builder.SetViewport(0, 0, destinationWidth, destinationHeight);
                _ = builder.NeverCull();

                _ = builder.SetExecute(encoder =>
                    Draw(encoder, graph, source, m_upPipeline, push));
            });
        }

        return chain[0];
    }

    public void Dispose() => Shutdown();

    private unsafe void Draw(IRenderPassEncoder encoder, Diligent.RenderGraph.RenderGraph graph,
        RGHandle source, RenderPipelineHandle pipeline, BloomPush push)
    {
        BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(source),
            graph.GetTextureGeneration(source));
        if (!bindGroup.IsValid)
        {
            return;
        }

        encoder.SetPipeline(pipeline);
        encoder.SetBindGroup(0, bindGroup);

        BloomPush constants = push;
        encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(BloomPush),
            &constants);
        encoder.Draw(3, 1, 0, 0);
    }

    private RenderPipelineHandle MakePipeline(string name, bool additive)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant(name, Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant(name, Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState color = new ColorTargetState
        {
            Format = BloomFormat,
        };

        if (additive)
        {
            color.Blend = BlendState.Additive;
        }

        ColorTargetState[] targets = [color];
        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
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

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private BindGroupHandle EnsureBindGroup(TextureViewHandle view, ulong generation)
    {
        if (!view.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = view;
        if (m_bindGroups.TryGetValue(key, out Entry existing))
        {
            if ((existing.Generation == generation) && existing.BindGroup.IsValid)
            {
                return existing.BindGroup;
            }

            if (existing.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref existing.BindGroup);
            }
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(view),
            BindGroupEntry.SamplerEntry(m_sampler),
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
            Generation = generation,
        };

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

        if (m_downPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_downPipeline);
        }

        if (m_upPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_upPipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    private struct Entry
    {
        public BindGroupHandle BindGroup;
        public ulong Generation;
    }
}
