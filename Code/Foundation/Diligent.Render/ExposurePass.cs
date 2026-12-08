using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Automatic exposure: the eye adapting to the scene.
///
/// One single pixel pass per view measures the frame's geometric mean luminance over a fixed
/// sixteen by sixteen grid of samples across the view's sub rectangle, and eases the PREVIOUS
/// adapted value towards it. The adapted pixel is a persistent per view ping pong, imported
/// into the graph so the tonemap reads it along a real edge, and the tonemap is what turns it
/// into a multiplier clamped to the authored exposure window.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources. A view's state is
/// reached through a REF into the list's span, where the Beef indexed the list directly: a C#
/// list's indexer hands back a copy of a struct, so a write through it would be lost.
public sealed class ExposurePass : IDisposable
{
    public const TextureFormat Format = TextureFormat.R16Float;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight;

    /// Per history slot (RenderFrame.HistorySlotFor), grown to however many a frame has.
    private readonly List<ViewState> m_views = [];

    /// Per (history slot, frame in flight).
    private readonly ViewSlots<Entry> m_bindGroups = new ViewSlots<Entry>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public ExposurePass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_bindGroups.SetFramesInFlight(m_framesInFlight);
    }

    public unsafe Result Initialize()
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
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
                Size = (uint)sizeof(ExposurePush),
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
            Label = "exposure.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Whether `viewIndex`'s last declared pass took the measured value outright (its first
    /// frame, or the first of another scene) instead of easing from the last frame.
    public bool Snapped(uint viewIndex) =>
        (viewIndex < (uint)m_views.Count) && m_views[(int)viewIndex].Snapped;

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

    /// Measures and adapts for one view. Answers the ADAPTED single pixel, left in ShaderRead
    /// for the tonemap to read, or an empty result when the pass cannot run. `sceneSerial`
    /// names the scene the view shows: when it changes the history is dropped and the new
    /// scene's exposure snaps, rather than easing from the old scene's over a second or two.
    public unsafe ExposureResult DeclareExposure(Diligent.RenderGraph.RenderGraph graph,
        RGHandle hdr, uint viewIndex, uint frameIndex, Float2 uvScale, Float2 uvOffset,
        float deltaSeconds, float adaptSpeed, ulong sceneSerial = 0)
    {
        ArgumentNullException.ThrowIfNull(graph);

        ExposureResult result = new ExposureResult();

        RenderPipelineHandle pipeline = EnsurePipeline();
        if (!pipeline.IsValid)
        {
            return result;
        }

        int view = (int)viewIndex;
        while (m_views.Count <= view)
        {
            // One per history slot, however many.
            m_views.Add(default);
        }

        ref ViewState state = ref CollectionsMarshal.AsSpan(m_views)[view];
        if (!EnsureState(ref state))
        {
            return result;
        }

        // Another scene in this view (a level loaded, or the slot taken by another view's
        // scene): its exposure starts at its own level, where easing from the old scene's read
        // as a dim and brighten at every level start.
        if (state.SceneSerial != sceneSerial)
        {
            state.Valid = false;
            state.SceneSerial = sceneSerial;
        }

        state.Snapped = !state.Valid;

        uint currentSlot = state.Current;
        uint previousSlot = currentSlot ^ 1;

        RGHandle previousHandle = graph.ImportTarget("exposure.prev",
            state.Textures[(int)previousSlot], state.Views[(int)previousSlot],
            ResourceState.ShaderRead, state.States[(int)previousSlot]);
        state.States[(int)previousSlot] = ResourceState.ShaderRead;

        RGHandle currentHandle = graph.ImportTarget("exposure.cur",
            state.Textures[(int)currentSlot], state.Views[(int)currentSlot],
            ResourceState.ShaderRead, state.States[(int)currentSlot]);
        state.States[(int)currentSlot] = ResourceState.ShaderRead;

        ExposurePush push = new ExposurePush
        {
            UvScale = uvScale,
            UvOffset = uvOffset,
            DtSpeed = System.Math.Max(deltaSeconds, 0.0f) * System.Math.Max(adaptSpeed, 0.0f),
            HistoryValid = state.Valid ? 1.0f : 0.0f,
        };

        TextureViewHandle previousView = state.Views[(int)previousSlot];

        // A slot PER VIEW AND FRAME. The previous view ping pongs every frame, so a slot keyed
        // on the view alone mismatches every frame, and rebuilding it then frees a set the
        // previous frame's command buffer is still reading. Folding the frame in means a slot
        // is only rewritten once that many frames have passed, its buffer long since done.
        _ = graph.AddRenderPass("exposure.measure", builder =>
        {
            _ = builder.SetColorTarget(0, currentHandle, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(hdr);
            _ = builder.ReadTexture(previousHandle);
            _ = builder.SetViewport(0, 0, 1, 1);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(viewIndex, frameIndex,
                    graph.GetTextureView(hdr), previousView,
                    graph.GetTextureGeneration(hdr));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);

                ExposurePush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(ExposurePush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        state.Valid = true;

        // Next frame writes the other slot.
        state.Current = previousSlot;

        result.Handle = currentHandle;
        result.View = state.Views[(int)currentSlot];
        result.Generation = state.Generation + currentSlot;
        return result;
    }

    public void Dispose() => Shutdown();

    private bool EnsureState(ref ViewState state)
    {
        if (state.Textures[0].IsValid)
        {
            return true;
        }

        for (int i = 0; i < 2; i++)
        {
            TextureDesc textureDesc = new TextureDesc
            {
                Format = Format,
                Width = 1,
                Height = 1,
                Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
                Label = "exposure.adapted",
            };

            if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
            {
                DestroyState(ref state);
                return false;
            }

            state.Textures[i] = texture;

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = Format,
                Dimension = TextureViewDimension.Texture2D,
            };

            if (!m_device.CreateTextureView(texture, viewDesc)
                .TryGetValue(out TextureViewHandle view))
            {
                DestroyState(ref state);
                return false;
            }

            state.Views[i] = view;
            state.States[i] = ResourceState.Undefined;
        }

        state.Current = 0;
        state.Valid = false;
        state.Generation += 2;
        return true;
    }

    private void DestroyState(ref ViewState state)
    {
        for (int i = 0; i < 2; i++)
        {
            if (state.Views[i].IsValid)
            {
                m_device.DestroyTextureView(ref state.Views[i]);
            }

            if (state.Textures[i].IsValid)
            {
                m_device.DestroyTexture(ref state.Textures[i]);
            }
        }

        state.Valid = false;
    }

    private RenderPipelineHandle EnsurePipeline()
    {
        ulong shaderVersion = m_shaders.Version("exposure_measure");
        if (m_pipeline.IsValid && (m_pipelineShaderVersion == shaderVersion))
        {
            return m_pipeline;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("exposure_measure",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("exposure_measure",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = Format,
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
            Label = "exposure.measure",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        m_pipeline = pipeline;
        m_pipelineShaderVersion = shaderVersion;
        return m_pipeline;
    }

    private BindGroupHandle EnsureBindGroup(uint view, uint frameIndex, TextureViewHandle hdr,
        TextureViewHandle previous, ulong generation)
    {
        if (!hdr.IsValid || !previous.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        ref Entry slot = ref m_bindGroups.At(view, frameIndex);

        if (slot.BindGroup.IsValid && (slot.Hdr == hdr) && (slot.Previous == previous)
            && (slot.Generation == generation))
        {
            return slot.BindGroup;
        }

        if (slot.BindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.BindGroup);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(hdr),
            BindGroupEntry.TextureEntry(previous),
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

        slot.BindGroup = bindGroup;
        slot.Hdr = hdr;
        slot.Previous = previous;
        slot.Generation = generation;
        return bindGroup;
    }

    private void Shutdown()
    {
        Span<Entry> groups = m_bindGroups.All;
        for (int i = 0; i < groups.Length; i++)
        {
            if (groups[i].BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref groups[i].BindGroup);
            }
        }

        Span<ViewState> states = CollectionsMarshal.AsSpan(m_views);
        for (int i = 0; i < states.Length; i++)
        {
            DestroyState(ref states[i]);
        }

        m_views.Clear();

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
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

    private struct ViewState
    {
        public TexturePair Textures;
        public ViewPair Views;
        public StatePair States;
        public uint Current;
        public bool Valid;
        public ulong Generation;

        /// The last declared pass took the measured value outright rather than easing.
        public bool Snapped;

        /// The scene the history belongs to (ExtractedScene.SceneSerial).
        public ulong SceneSerial;
    }

    private struct Entry
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle Hdr;
        public TextureViewHandle Previous;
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
