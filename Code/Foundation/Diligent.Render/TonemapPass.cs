using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Maps a high dynamic range image down to what a display can show, compositing the bloom and
/// the occlusion on the way.
///
/// Declared once per view, after that view's forward pass.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class TonemapPass : IDisposable
{
    private const TextureFormat HdrFormatConst = TextureFormat.RGBA16Float;

    /// One frame can hold views with DIFFERENT target formats, an offscreen thumbnail beside
    /// the window say, so the pipelines are cached per format. Destroying one on a format
    /// mismatch would destroy a pipeline an earlier view of the same frame still refers to.
    private const int MaxPipelineFormats = 4;

    /// How many textures the composite binds, which the Beef said in `BindGroupInputs&lt;5&gt;`.
    private const int InputCount = 5;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight = 2;

    /// Per (view and use, frame in flight), however many views a frame has. Two uses per view
    /// a frame: the scene's tone map, and a scaled view's present copy.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineArray m_pipelines;

    /// Linear and clamped, for the bloom composite.
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public TonemapPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
        m_slots.SetFramesInFlight(m_framesInFlight);
    }

    public static TextureFormat HdrFormat => HdrFormatConst;

    public unsafe Result Initialize()
    {
        // The scene, the bloom, the occlusion, the adapted luminance and the grading table,
        // all sampled through one linear sampler.
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(4, RHI.ShaderStage.Fragment),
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
                Size = (uint)sizeof(TonemapPush),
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
            Label = "tonemap.bloomSampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Declares the pass: read the scene, the bloom and the occlusion, and write the display
    /// image into this view's sub rectangle.
    ///
    /// The bind group is built at EXECUTE time, because the inputs are transients the graph
    /// only resolves then.
    ///
    /// The five optional values are NULLABLE where the Beef defaulted them to a constructed
    /// value: a C# default argument has to be a constant, and none of these is.
    public unsafe void DeclareTonemap(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        RGHandle bloom, RGHandle ao, RGHandle ldr, bool clearColor, ClearColor clear,
        TextureFormat ldrFormat, int viewportX, int viewportY, uint viewportWidth,
        uint viewportHeight, uint frameIndex, uint viewIndex, float exposure = 1.0f,
        float bloomIntensity = 0.0f, Float2? uvScale = null, Float2? uvOffset = null,
        float aoStrength = 0.0f, bool debugShowAo = false, bool agx = true,
        bool sceneYFlipped = false, TonemapAutoExposure? autoExposure = null,
        TonemapGrading? grading = null, bool copyOnly = false,
        ContentRotation turn = ContentRotation.None, Float4? fade = null)
    {
        ArgumentNullException.ThrowIfNull(graph);

        RenderPipelineHandle pipeline = EnsurePipeline(ldrFormat);
        if (!pipeline.IsValid)
        {
            return;
        }

        TonemapAutoExposure auto = autoExposure ?? new TonemapAutoExposure();
        TonemapGrading grade = grading ?? new TonemapGrading();

        // The present copy has slots of its own: the tone map's group for this view is still
        // referenced by commands recorded earlier in the frame.
        uint use = copyOnly ? 1u : 0u;
        uint viewUse = (viewIndex * 2) + use;

        // The scene input is mirrored on a backend that flips clip space, unless the temporal
        // resolve already unmirrored it; the shader compensates here when it did not.
        bool flipSceneY = sceneYFlipped && m_device.NeedsClipSpaceYFlip;

        // Both are optional, and an unbound slot falls back to the scene view: any valid
        // texture will do, because the shader gates on the flags rather than on the binding.
        bool autoOn = auto.View.IsValid && auto.Enabled;
        bool gradeOn = grade.View.IsValid && (grade.LutSize >= 2.0f);

        TonemapPush push = new TonemapPush
        {
            Exposure = exposure,
            BloomIntensity = bloomIntensity,
            UvScale = uvScale ?? new Float2(1, 1),
            UvOffset = uvOffset ?? new Float2(0, 0),
            AoStrength = aoStrength,
            DebugShowAo = debugShowAo ? 1.0f : 0.0f,
            Operator = copyOnly ? 2.0f : (agx ? 1.0f : 0.0f),
            FlipSceneY = flipSceneY ? 1.0f : 0.0f,
            AutoExposure = autoOn ? 1.0f : 0.0f,
            AutoKey = auto.Key,
            AutoMin = auto.MinExposure,
            AutoMax = auto.MaxExposure,
            GradeIntensity = gradeOn ? grade.Intensity : 0.0f,
            LutSize = gradeOn ? grade.LutSize : 0.0f,
            EncodeOutput = EncodesOnWrite(ldrFormat) ? 0.0f : 1.0f,
            Rotation = (uint)turn,

            // The present copy's image is already faded.
            Fade = copyOnly ? new Float4(0, 0, 0, 0) : (fade ?? new Float4(0, 0, 0, 0)),
        };

        LoadOp load = clearColor ? LoadOp.Clear : LoadOp.Load;
        TextureViewHandle autoView = autoOn ? auto.View : TextureViewHandle.Invalid;
        ulong autoGeneration = autoOn ? auto.Generation : 0;
        RGHandle autoHandle = auto.Handle;
        TextureViewHandle lutView = gradeOn ? grade.View : TextureViewHandle.Invalid;
        ulong lutUid = gradeOn ? grade.Uid : 0;

        _ = graph.AddRenderPass("tonemap", builder =>
        {
            _ = builder.SetColorTarget(0, ldr, load, StoreOp.Store, clear);
            _ = builder.ReadTexture(hdr);
            _ = builder.ReadTexture(bloom);
            _ = builder.ReadTexture(ao);
            if (autoView.IsValid && autoHandle.IsValid)
            {
                _ = builder.ReadTexture(autoHandle);
            }

            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                TextureViewHandle hdrView = graph.GetTextureView(hdr);
                ulong hdrGeneration = graph.GetTextureGeneration(hdr);
                BindGroupInputs inputs = new BindGroupInputs(InputCount);
                inputs.Set(0, hdrView, hdrGeneration);
                inputs.Set(1, graph.GetTextureView(bloom), graph.GetTextureGeneration(bloom));
                inputs.Set(2, graph.GetTextureView(ao), graph.GetTextureGeneration(ao));

                // Unused bindings take the HDR view, as the layout needs a texture there.
                inputs.Set(3, autoView.IsValid ? autoView : hdrView,
                    autoView.IsValid ? autoGeneration : hdrGeneration);
                inputs.Set(4, lutView.IsValid ? lutView : hdrView,
                    lutView.IsValid ? lutUid : hdrGeneration);
                BindGroupHandle bindGroup = EnsureBindGroup(viewUse, frameIndex, inputs);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);

                TonemapPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(TonemapPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    public void Dispose() => Shutdown();

    /// Whether the target turns what the shader writes into display values by itself: an sRGB
    /// format encodes on write, and a float target is linear and encoded wherever it is shown.
    /// Only a plain UNORM target takes the display encoding as written.
    private static bool EncodesOnWrite(TextureFormat format) =>
        TextureFormats.IsSrgb(format) || TextureFormats.IsFloat(format);

    /// The pipeline for a target format, built once and rebuilt only when the shader reloads.
    ///
    /// NEVER destroyed on a format mismatch: a frame can hold views with different formats,
    /// and an earlier view's commands still refer to their pipeline.
    private RenderPipelineHandle EnsurePipeline(TextureFormat format)
    {
        ulong shaderVersion = m_shaders.Version("tonemap");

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

        ShaderModuleHandle vertex = m_shaders.GetVariant("tonemap", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("tonemap",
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

        // More distinct formats in one run than slots is not a real case, so the first is
        // evicted rather than the cache growing.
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
            Label = "tonemap",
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

    /// One group per (view, frame) slot, kept while EVERY input is the same view of the same
    /// texture (BindGroupInputs: the HDR, bloom and AO transients, the adapted exposure and the
    /// grading LUT, each with its generation). One generation folded from them all collided:
    /// the exposure's two ping pong textures, folded in with the transients', could land on
    /// last frame's value, and the group kept the other exposure texture, so every other frame
    /// showed a stale exposure.
    private BindGroupHandle EnsureBindGroup(uint viewUse, uint frameIndex,
        BindGroupInputs inputs)
    {
        if (!inputs.Complete)
        {
            return BindGroupHandle.Invalid;
        }

        ref Slot slot = ref m_slots.At(viewUse, frameIndex);
        if (slot.Group.IsValid && slot.Inputs.Matches(inputs))
        {
            return slot.Group;
        }

        if (slot.Group.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.Group);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(inputs.View(0)),
            BindGroupEntry.TextureEntry(inputs.View(1)),
            BindGroupEntry.TextureEntry(inputs.View(2)),
            BindGroupEntry.TextureEntry(inputs.View(3)),
            BindGroupEntry.TextureEntry(inputs.View(4)),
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
        slot.Inputs = inputs;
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

    /// A view's bind group for one frame in flight, and what it was built from.
    private struct Slot
    {
        public BindGroupHandle Group;
        public BindGroupInputs Inputs;
    }

    [InlineArray(MaxPipelineFormats)]
    private struct PipelineArray
    {
        private PipelineEntry m_element;
    }
}
