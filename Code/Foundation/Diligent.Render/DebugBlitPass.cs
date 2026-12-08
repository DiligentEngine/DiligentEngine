using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// The editor's debug view: ANY named graph texture, shown in the viewport.
///
/// A fullscreen pass declared after the compose chain and before the overlays, so it
/// overwrites the view's sub rectangle with the chosen resource run through a channel select,
/// a range remap and, for a depth source, a linearisation. The gizmos and overlays still draw
/// over the top.
///
/// Reading the source is a REAL graph edge, so the transient aliasing keeps that resource
/// alive as far as this pass with nothing special asked of it. The source binds as
/// unfilterable and the shader reads it by load rather than by sampling, so every format
/// works; a depth resource binds through its depth only view.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class DebugBlitPass : IDisposable
{
    private const int MaxPipelineFormats = 4;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight;

    /// Per (view, frame in flight), however many views a frame has.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineArray m_pipelines;

    public DebugBlitPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_slots.SetFramesInFlight(m_framesInFlight);
    }

    public unsafe Result Initialize()
    {
        // Read by load, with no sampler: unfilterable accepts every colour format, and a
        // depth source binds through its depth only view.
        BindGroupLayoutEntry textureEntry = BindGroupLayoutEntry.SampledTexture(0,
            RHI.ShaderStage.Fragment);
        textureEntry.TextureSampleType = TextureSampleType.UnfilterableFloat;

        BindGroupLayoutEntry[] entries = [textureEntry];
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
                Size = (uint)sizeof(DebugBlitPush),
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

        return Result.Ok;
    }

    /// Reads any single sampled graph texture and overwrites the view's sub rectangle of the
    /// final image with its visualisation. A depth source selects the depth only view and the
    /// linearisation the configuration asks for.
    public unsafe void DeclareDebugBlit(Diligent.RenderGraph.RenderGraph graph, RGHandle source,
        RGHandle ldr, TextureFormat ldrFormat, int viewportX, int viewportY, uint viewportWidth,
        uint viewportHeight, uint frameIndex, uint viewIndex, float sourceWidth,
        float sourceHeight, bool sourceIsDepth, ViewDebugView config)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(config);

        RenderPipelineHandle pipeline = EnsurePipeline(ldrFormat);
        if (!pipeline.IsValid)
        {
            return;
        }

        DebugBlitPush push = new DebugBlitPush
        {
            UvScaleX = 1.0f,
            UvScaleY = 1.0f,
            UvOffsetX = 0.0f,
            UvOffsetY = 0.0f,
            SourceWidth = sourceWidth,
            SourceHeight = sourceHeight,
            RangeMin = config.RangeMin,
            RangeMax = config.RangeMax,
            NearZ = config.NearZ,
            FarZ = config.FarZ,
            Mode = (uint)config.Channel & 7,
        };

        if (sourceIsDepth && config.LinearizeDepth)
        {
            push.Mode |= 16;
        }

        _ = graph.AddRenderPass("debug.blit", builder =>
        {
            _ = builder.SetColorTarget(0, ldr, LoadOp.Load, StoreOp.Store);
            _ = builder.ReadTexture(source);
            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                TextureViewHandle view = sourceIsDepth
                    ? graph.GetDepthOnlyTextureView(source)
                    : graph.GetTextureView(source);
                if (!view.IsValid)
                {
                    view = graph.GetTextureView(source);
                }

                BindGroupHandle bindGroup = EnsureBindGroup(viewIndex, frameIndex, view,
                    graph.GetTextureGeneration(source));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);

                DebugBlitPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(DebugBlitPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    public void Dispose() => Shutdown();

    private RenderPipelineHandle EnsurePipeline(TextureFormat format)
    {
        ulong shaderVersion = m_shaders.Version("debug_blit");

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

        ShaderModuleHandle vertex = m_shaders.GetVariant("debug_blit",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("debug_blit",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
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

        // More formats than the cache holds: the first is the one to evict.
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
            Label = "debug.blit",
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
        TextureViewHandle source, ulong generation)
    {
        if (!source.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);
        if (slot.Group.IsValid && (slot.View == source) && (slot.Generation == generation))
        {
            return slot.Group;
        }

        if (slot.Group.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.Group);
        }

        BindGroupEntry[] entries = [BindGroupEntry.TextureEntry(source)];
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
        slot.View = source;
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
