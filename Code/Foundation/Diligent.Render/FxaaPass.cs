using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Fast approximate antialiasing: one pass over the tone mapped image that finds the edges by
/// their luminance and blends along them.
///
/// The cheap alternative to the temporal resolve, and the one a view falls back to when it
/// cannot keep a history: no reprojection, no ghosting, and no accumulated detail either.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class FxaaPass : IDisposable
{
    /// One frame can hold views with different target formats, so the pipelines are cached
    /// per format rather than destroyed on a mismatch.
    private const int MaxPipelineFormats = 4;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight = 2;

    /// Per (view, frame in flight), however many views a frame has.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineArray m_pipelines;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public FxaaPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
        m_slots.SetFramesInFlight(m_framesInFlight);
    }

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
                Size = (uint)sizeof(FxaaPush),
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
            Label = "fxaa.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Declares the pass: read the tone mapped image and write the final one, into this
    /// view's sub rectangle.
    public unsafe void DeclareFxaa(Diligent.RenderGraph.RenderGraph graph, RGHandle source,
        RGHandle ldr, bool clearColor, ClearColor clear, TextureFormat ldrFormat, int viewportX,
        int viewportY, uint viewportWidth, uint viewportHeight, uint frameIndex, uint viewIndex,
        Float2 texelSize, Float2 uvScale, Float2 uvOffset, float subpixelQuality = 0.75f)
    {
        ArgumentNullException.ThrowIfNull(graph);

        RenderPipelineHandle pipeline = EnsurePipeline(ldrFormat);
        if (!pipeline.IsValid)
        {
            return;
        }

        // The edge thresholds: the relative one, and the absolute floor below which a difference
        // is noise rather than an edge. Then whether the source is linear: it is the tonemap's
        // intermediate in the target's format, and an sRGB target decodes to linear on sampling
        // while a float one holds linear values, so the luma is told which it reads.
        bool linearInput = TextureFormats.IsSrgb(ldrFormat) || TextureFormats.IsFloat(ldrFormat);
        FxaaPush push = new FxaaPush
        {
            TexelSize = texelSize,
            UvScale = uvScale,
            UvOffset = uvOffset,
            SubpixelQuality = subpixelQuality,
            EdgeThreshold = 0.166f,
            EdgeThresholdMin = 0.0312f,
            LinearInput = linearInput ? 1.0f : 0.0f,
        };

        LoadOp load = clearColor ? LoadOp.Clear : LoadOp.Load;

        _ = graph.AddRenderPass("fxaa", builder =>
        {
            _ = builder.SetColorTarget(0, ldr, load, StoreOp.Store, clear);
            _ = builder.ReadTexture(source);
            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(viewIndex, frameIndex,
                    graph.GetTextureView(source), graph.GetTextureGeneration(source));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);

                FxaaPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(FxaaPush),
                    &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    public void Dispose() => Shutdown();

    private RenderPipelineHandle EnsurePipeline(TextureFormat format)
    {
        ulong shaderVersion = m_shaders.Version("fxaa");

        int index = -1;
        for (int i = 0; i < MaxPipelineFormats; i++)
        {
            if (m_pipelines[i].Pipeline.IsValid && (m_pipelines[i].Format == format))
            {
                index = i;
                break;
            }
        }

        if ((index >= 0) && (m_pipelines[index].ShaderVersion == shaderVersion))
        {
            return m_pipelines[index].Pipeline;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("fxaa", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("fxaa", Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        if (index < 0)
        {
            for (int i = 0; i < MaxPipelineFormats; i++)
            {
                if (!m_pipelines[i].Pipeline.IsValid)
                {
                    index = i;
                    break;
                }
            }
        }

        if (index < 0)
        {
            index = 0;
        }

        if (m_pipelines[index].Pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipelines[index].Pipeline);
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = format,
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
            Label = "fxaa",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        m_pipelines[index].Pipeline = pipeline;
        m_pipelines[index].Format = format;
        m_pipelines[index].ShaderVersion = shaderVersion;
        return pipeline;
    }

    private BindGroupHandle EnsureBindGroup(uint viewIndex, uint frameIndex,
        TextureViewHandle sourceView, ulong generation)
    {
        if (!sourceView.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);
        if (slot.Group.IsValid && (slot.View == sourceView) && (slot.Generation == generation))
        {
            return slot.Group;
        }

        if (slot.Group.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.Group);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(sourceView),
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

        slot.Group = bindGroup;
        slot.View = sourceView;
        slot.Generation = generation;
        return bindGroup;
    }

    private void Shutdown()
    {
        Span<Slot> slots = m_slots.All;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].Group.IsValid)
            {
                m_device.DestroyBindGroup(ref slots[i].Group);
            }
        }

        for (int i = 0; i < MaxPipelineFormats; i++)
        {
            if (m_pipelines[i].Pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_pipelines[i].Pipeline);
            }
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

    /// A view's bind group for one frame in flight, and the source it was built over.
    private struct Slot
    {
        public BindGroupHandle Group;
        public TextureViewHandle View;
        public ulong Generation;
    }

    [InlineArray(MaxPipelineFormats)]
    private struct PipelineArray
    {
        private PipelineEntry m_element;
    }
}
