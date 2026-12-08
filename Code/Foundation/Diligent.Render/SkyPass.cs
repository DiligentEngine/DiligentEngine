using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Draws the sky behind everything else.
///
/// A fullscreen triangle that reconstructs the world ray through each pixel and samples the
/// environment cube along it, DEPTH TESTED but not writing: it fills only where nothing was
/// drawn, which is what makes it a backdrop rather than an overdraw of the whole screen.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class SkyPass : IDisposable
{
    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight = 2;

    /// One pipeline per target layout. Views of one frame can draw the sky into different
    /// layouts (an MSAA viewport beside a Game tab without), and a pass declared earlier in the
    /// frame holds its pipeline until the graph runs: replacing one per view would destroy a
    /// pipeline a declared pass still draws with.
    private readonly List<Pipeline> m_pipelines = [];

    /// Per (view, frame in flight), however many views a frame has: the main views and the
    /// probe capture faces beside them.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;

    /// The shader version they were built at (hot reload).
    private ulong m_pipelineShaderVersion;

    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public SkyPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
        m_slots.SetFramesInFlight(m_framesInFlight);
    }

    public Result Initialize()
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0,
                RHI.ShaderStage.Vertex | RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment,
                TextureViewDimension.TextureCube),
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
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "sky.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Declares the sky: load the colour, test against the depth without writing it, and draw
    /// the fullscreen triangle.
    public void DeclareSky(Diligent.RenderGraph.RenderGraph graph, RGHandle color,
        RGHandle velocity, RGHandle depth, RGHandle env, TextureViewHandle envView,
        TextureFormat colorFormat, TextureFormat depthFormat, Float4x4 invViewProj,
        Float4x4 prevViewProj, Float2 jitter, Float2 prevJitter, Float3 cameraPos,
        float backgroundIntensity, Float3 sunDir, float sunSize, Float3 sunColor,
        float sunIntensity, int viewportX, int viewportY, uint viewportWidth,
        uint viewportHeight, uint frameIndex, uint viewIndex, ulong envUid, uint samples = 1,
        RGSubresourceRange colorSub = default)
    {
        ArgumentNullException.ThrowIfNull(graph);

        RenderPipelineHandle pipeline = EnsurePipeline(colorFormat, depthFormat, samples);
        if (!pipeline.IsValid || !envView.IsValid)
        {
            return;
        }

        SkyUniform uniform = new SkyUniform
        {
            InvViewProj = invViewProj,
            PrevViewProj = prevViewProj,
            CameraPos = cameraPos,
            BackgroundIntensity = backgroundIntensity,
            SunDirection = sunDir,
            SunAngularSizeDegrees = sunSize,
            SunColor = sunColor,
            SunIntensity = sunIntensity,
            Jitter = jitter,
            PrevJitter = prevJitter,
            SceneYSign = m_device.NeedsClipSpaceYFlip ? -1.0f : 1.0f,
        };

        ulong uid = envUid;
        _ = graph.AddRenderPass("sky", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store, ClearColor.Black,
                colorSub);

            // The camera's own motion, which the temporal resolve needs even where
            // nothing was drawn.
            _ = builder.SetColorTarget(1, velocity, LoadOp.Load, StoreOp.Store);
            _ = builder.SetReadOnlyDepthTarget(depth);

            // Orders the environment precompute ahead of this, and barriers it readable.
            _ = builder.ReadTexture(env);

            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(viewIndex, frameIndex, envView, uid,
                    uniform);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    public void Dispose() => Shutdown();

    private RenderPipelineHandle EnsurePipeline(TextureFormat colorFormat,
        TextureFormat depthFormat, uint samples)
    {
        uint sampleCount = System.Math.Max(samples, 1u);
        ulong shaderVersion = m_shaders.Version("sky");

        if (shaderVersion != m_pipelineShaderVersion)
        {
            // A reload, which lands between frames: every layout's pipeline is rebuilt as it is
            // asked for. The device keeps the old ones while frames in flight use them.
            DestroyPipelines();
            m_pipelineShaderVersion = shaderVersion;
        }

        foreach (Pipeline cached in CollectionsMarshal.AsSpan(m_pipelines))
        {
            if ((cached.Color == colorFormat) && (cached.Depth == depthFormat)
                && (cached.Samples == sampleCount))
            {
                return cached.Handle;
            }
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("sky", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("sky", Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
            },
            new ColorTargetState
            {
                Format = RenderFormats.GVelocity,
            },
        ];

        FragmentState fragmentState = new FragmentState
        {
            Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
            Targets = targets,
        };

        // Tested but NOT written, and passing at the far plane: the sky fills only what
        // nothing else covered.
        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = depthFormat,
            DepthTestEnabled = true,
            DepthWriteEnabled = false,

            // The sky sits AT the far plane: only a cleared pixel passes.
            DepthCompare = Depth.NearerOrEqual,
        };

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Fragment = fragmentState,
            DepthStencil = depthStencil,
            Label = "sky",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        // The sky draws into the scene's own attachments, so it matches their sample count.
        desc.Multisample.Count = sampleCount;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        m_pipelines.Add(new Pipeline
        {
            Color = colorFormat,
            Depth = depthFormat,
            Samples = sampleCount,
            Handle = pipeline,
        });

        return pipeline;
    }

    private void DestroyPipelines()
    {
        Span<Pipeline> cached = CollectionsMarshal.AsSpan(m_pipelines);
        for (int i = 0; i < cached.Length; i++)
        {
            m_device.DestroyRenderPipeline(ref cached[i].Handle);
        }

        m_pipelines.Clear();
    }

    /// The environment's identity is the view AND the context's own id: the id catches an
    /// address that came back around after a context was evicted.
    private unsafe BindGroupHandle EnsureBindGroup(uint viewIndex, uint frameIndex,
        TextureViewHandle envView, ulong envUid, SkyUniform uniform)
    {
        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);

        if (!slot.Ubo.IsValid)
        {
            BufferDesc desc = new BufferDesc
            {
                Size = (ulong)Unsafe.SizeOf<SkyUniform>(),
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
                Label = "sky.ubo",
            };

            if (!m_device.CreateBuffer(desc).TryGetValue(out slot.Ubo))
            {
                return BindGroupHandle.Invalid;
            }
        }

        SkyUniform* mapped = (SkyUniform*)m_device.Map(slot.Ubo);
        if (mapped != null)
        {
            *mapped = uniform;
            m_device.Unmap(slot.Ubo);
        }

        if (!slot.BindGroup.IsValid || (slot.Env != envView) || (slot.EnvUid != envUid))
        {
            if (slot.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref slot.BindGroup);
            }

            BindGroupEntry[] entries =
            [
                BindGroupEntry.BufferEntry(slot.Ubo, 0, (ulong)Unsafe.SizeOf<SkyUniform>()),
                BindGroupEntry.TextureEntry(envView),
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
            slot.Env = envView;
            slot.EnvUid = envUid;
        }

        return slot.BindGroup;
    }

    private void Shutdown()
    {
        Span<Slot> slots = m_slots.All;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref slots[i].BindGroup);
            }

            if (slots[i].Ubo.IsValid)
            {
                m_device.DestroyBuffer(ref slots[i].Ubo);
            }
        }

        DestroyPipelines();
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

    /// One slot's uniform buffer and the group over it.
    private struct Slot
    {
        public BufferHandle Ubo;
        public BindGroupHandle BindGroup;
        public TextureViewHandle Env;
        public ulong EnvUid;
    }

    /// One target layout's pipeline.
    private struct Pipeline
    {
        public TextureFormat Color;
        public TextureFormat Depth;
        public uint Samples;
        public RenderPipelineHandle Handle;
    }
}
