using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Resolves the multisampled depth and auxiliary targets down to single sampled ones.
///
/// The post effects read a normal, a velocity and a depth per PIXEL rather than per sample,
/// so a multisampled view has to hand them a resolved copy. This takes the FIRST SAMPLE of
/// each rather than averaging: averaging a depth or a normal across an edge produces a value
/// that describes neither surface.
///
/// One instance serves every view, since the pipeline does not depend on the view.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class MsaaResolvePass : IDisposable
{
    /// How many textures the resolve binds: the normal, velocity, material and depth, then the
    /// albedo. The Beef said it in `BindGroupCache&lt;5&gt;`'s type argument.
    private const int InputCount = 5;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// One pipeline per depth format: each declared pass resolves with the pipeline it was
    /// declared with, whatever views later in the frame ask for.
    private readonly List<PipelineForDepth> m_pipelines = [];

    /// Keyed by the depth view, rebuilt when ANY of the five inputs is a different view or
    /// texture: a transient is reallocated between frames, and checking depth alone kept
    /// another frame's normal, velocity or material bound.
    private readonly BindGroupCache m_bindGroups = new BindGroupCache();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;

    /// The shader version they were built at (hot reload).
    private ulong m_pipelineShaderVersion;

    public MsaaResolvePass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    public Result Initialize()
    {
        // Five MULTISAMPLED textures and no sampler: the shader loads a given sample rather
        // than filtering, which is the only thing that makes sense across an edge. The normal,
        // velocity, material and depth, then the diffuse albedo screen space GI reads.
        BindGroupLayoutEntry[] entries = new BindGroupLayoutEntry[InputCount];
        for (int i = 0; i < InputCount; i++)
        {
            entries[i] = BindGroupLayoutEntry.SampledTexture((uint)i, RHI.ShaderStage.Fragment);
            entries[i].TextureMultisampled = true;

            // A multisampled binding may not declare a FILTERABLE sample type: every one of
            // these is loaded rather than sampled, so unfilterable is both required and
            // correct. One backend tolerates the other spelling; the other rejects it.
            entries[i].TextureSampleType = TextureSampleType.UnfilterableFloat;
        }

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

        // The pipeline itself is built lazily, keyed on the scene's depth format, so a host
        // using a different one still gets a valid pipeline.
        return Result.Ok;
    }

    /// Declares the resolve into fresh single sampled transients. Invalid handles mean no
    /// pass was emitted.
    public MsaaResolveOutputs DeclareResolve(Diligent.RenderGraph.RenderGraph graph,
        RGHandle msaaDepth, RGHandle msaaNormal, RGHandle msaaVelocity, RGHandle msaaMaterial,
        RGHandle msaaAlbedo, TextureFormat depthFormat, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(graph);

        MsaaResolveOutputs outputs = new MsaaResolveOutputs();
        if ((width == 0) || (height == 0))
        {
            return outputs;
        }

        RenderPipelineHandle pipeline = PipelineFor(depthFormat);
        if (!pipeline.IsValid)
        {
            return outputs;
        }

        outputs.Normal = graph.CreateTransient("msaa.resolvedNormal",
            new RGTextureDesc(RenderFormats.GNormal, width, height));
        outputs.Velocity = graph.CreateTransient("msaa.resolvedVelocity",
            new RGTextureDesc(RenderFormats.GVelocity, width, height));
        outputs.Material = graph.CreateTransient("msaa.resolvedMaterial",
            new RGTextureDesc(RenderFormats.GMaterial, width, height));
        outputs.Albedo = graph.CreateTransient("msaa.resolvedAlbedo",
            new RGTextureDesc(RenderFormats.GAlbedo, width, height));
        outputs.Depth = graph.CreateTransient("msaa.resolvedDepth",
            new RGTextureDesc(depthFormat, width, height));

        MsaaResolveOutputs resolved = outputs;
        _ = graph.AddRenderPass("msaa.resolve", builder =>
        {
            _ = builder.SetColorTarget(0, resolved.Normal, LoadOp.DontCare, StoreOp.Store);
            _ = builder.SetColorTarget(1, resolved.Velocity, LoadOp.DontCare, StoreOp.Store);
            _ = builder.SetColorTarget(2, resolved.Material, LoadOp.DontCare, StoreOp.Store);
            _ = builder.SetColorTarget(3, resolved.Albedo, LoadOp.DontCare, StoreOp.Store);

            // The depth is written wholly through the shader's own depth output, so
            // there is nothing worth loading.
            _ = builder.SetDepthTarget(resolved.Depth, LoadOp.DontCare, StoreOp.Store);

            _ = builder.ReadTexture(msaaNormal);
            _ = builder.ReadTexture(msaaVelocity);
            _ = builder.ReadTexture(msaaMaterial);
            _ = builder.ReadTexture(msaaDepth);
            _ = builder.ReadTexture(msaaAlbedo);

            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupInputs inputs = new BindGroupInputs(InputCount);
                inputs.Set(0, graph.GetTextureView(msaaNormal),
                    graph.GetTextureGeneration(msaaNormal));
                inputs.Set(1, graph.GetTextureView(msaaVelocity),
                    graph.GetTextureGeneration(msaaVelocity));
                inputs.Set(2, graph.GetTextureView(msaaMaterial),
                    graph.GetTextureGeneration(msaaMaterial));
                inputs.Set(3, graph.GetTextureView(msaaDepth),
                    graph.GetTextureGeneration(msaaDepth));
                inputs.Set(4, graph.GetTextureView(msaaAlbedo),
                    graph.GetTextureGeneration(msaaAlbedo));
                BindGroupHandle bindGroup = EnsureBindGroup(inputs);
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        return outputs;
    }

    public void Dispose() => Shutdown();

    private RenderPipelineHandle PipelineFor(TextureFormat depthFormat)
    {
        ulong shaderVersion = m_shaders.Version("msaa_resolve");
        if (shaderVersion != m_pipelineShaderVersion)
        {
            // A reload, which lands between frames: each format's pipeline is rebuilt as it is
            // asked for. The device keeps the old ones while frames in flight use them.
            DestroyPipelines();
            m_pipelineShaderVersion = shaderVersion;
        }

        foreach (PipelineForDepth cached in CollectionsMarshal.AsSpan(m_pipelines))
        {
            if (cached.Depth == depthFormat)
            {
                return cached.Handle;
            }
        }

        RenderPipelineHandle made = MakePipeline(depthFormat);
        if (made.IsValid)
        {
            m_pipelines.Add(new PipelineForDepth
            {
                Depth = depthFormat,
                Handle = made,
            });
        }

        return made;
    }

    private void DestroyPipelines()
    {
        Span<PipelineForDepth> cached = CollectionsMarshal.AsSpan(m_pipelines);
        for (int i = 0; i < cached.Length; i++)
        {
            m_device.DestroyRenderPipeline(ref cached[i].Handle);
        }

        m_pipelines.Clear();
    }

    private RenderPipelineHandle MakePipeline(TextureFormat depthFormat)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("msaa_resolve",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("msaa_resolve",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState { Format = RenderFormats.GNormal },
            new ColorTargetState { Format = RenderFormats.GVelocity },
            new ColorTargetState { Format = RenderFormats.GMaterial },
            new ColorTargetState { Format = RenderFormats.GAlbedo },
        ];

        // The depth is written from the shader, and a backend gates that write on the depth
        // TEST being enabled, so the test is on and always passes: the target's previous
        // contents are irrelevant to a fullscreen overwrite.
        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = depthFormat,
            DepthTestEnabled = true,
            DepthWriteEnabled = true,
            DepthCompare = CompareFunction.Always,
        };

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = depthStencil,
            Label = "msaa_resolve",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        // The OUTPUT is single sampled, whatever the inputs are.
        desc.Multisample.Count = 1;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private BindGroupHandle EnsureBindGroup(BindGroupInputs inputs)
    {
        if (!inputs.Complete)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle depth = inputs.View(3);
        BindGroupHandle cached = m_bindGroups.Find(depth, inputs, out BindGroupHandle stale);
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
            BindGroupEntry.TextureEntry(inputs.View(1)),
            BindGroupEntry.TextureEntry(inputs.View(2)),
            BindGroupEntry.TextureEntry(depth),
            BindGroupEntry.TextureEntry(inputs.View(4)),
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

        m_bindGroups.Store(depth, inputs, bindGroup);
        return bindGroup;
    }

    private void Shutdown()
    {
        m_bindGroups.Release(bindGroup =>
        {
            BindGroupHandle group = bindGroup;
            m_device.DestroyBindGroup(ref group);
        });

        DestroyPipelines();
        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    /// One depth format's pipeline.
    private struct PipelineForDepth
    {
        public TextureFormat Depth;
        public RenderPipelineHandle Handle;
    }
}
