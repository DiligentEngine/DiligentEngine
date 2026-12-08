using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Ambient occlusion: how much of the sky each pixel can actually see.
///
/// Owns both estimators and the blur and composite they share. The result is applied to the
/// scene BEFORE the temporal resolve, so the resolve stabilises the occlusion; applying it
/// afterwards leaves it wobbling under the jitter.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class AoPass : IDisposable
{
    public const TextureFormat AoFormat = TextureFormat.R8Unorm;

    /// Matches the scene's own.
    private const TextureFormat HdrFormat = TextureFormat.RGBA16Float;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Keyed by the first texture's handle, with the second and the combined generation
    /// beside it. The graph ALIASES its transients, so a cache on the handles alone
    /// thrashes mid frame; a replaced group is destroyed, and the device keeps it while the
    /// frame that used it is in flight.
    private readonly Dictionary<TextureViewHandle, Entry> m_bindGroups = [];

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_gtaoLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_ssaoLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_blurLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_applyLayout = PipelineLayoutHandle.Invalid;

    private RenderPipelineHandle m_gtaoPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_ssaoPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_blurPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_applyPipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;

    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    public AoPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
    }

    public static TextureFormat Format => AoFormat;

    public unsafe Result Initialize()
    {
        // Two sampled textures and a sampler, shared by every one of these passes.
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        // Every one of these samples through the POINT sampler, and the slots take depth as
        // well as colour across the passes, so both are declared unfilterable and the sampler
        // non filtering: one backend requires that pairing, and the others ignore it.
        entries[0].TextureSampleType = TextureSampleType.UnfilterableFloat;
        entries[1].TextureSampleType = TextureSampleType.UnfilterableFloat;
        entries[2].SamplerNonFiltering = true;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        m_gtaoLayout = MakePipelineLayout((uint)sizeof(GtaoPush));
        m_ssaoLayout = MakePipelineLayout((uint)sizeof(SsaoPush));
        m_blurLayout = MakePipelineLayout((uint)sizeof(AoBlurPush));
        m_applyLayout = MakePipelineLayout((uint)sizeof(AoApplyPush));
        if (!m_gtaoLayout.IsValid || !m_ssaoLayout.IsValid || !m_blurLayout.IsValid
            || !m_applyLayout.IsValid)
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,

            // Nearest THROUGHOUT, the mip filter included: a linear mip filter counts as
            // filtering, which an unfilterable binding refuses.
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "ao.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        if (!RebuildPipelines())
        {
            return ErrorCode.Unknown;
        }

        m_pipelineShaderVersion = ShaderVersion();
        return Result.Ok;
    }

    /// Declares the occlusion for one view, and answers the blurred result. An invalid handle
    /// means the mode is off. `budget` is what it may cost (a quality level's tier). The
    /// viewport is the view's rectangle of the width x height targets: the projection covers
    /// that rectangle, not the whole texture (split screen).
    public RGHandle DeclareAo(Diligent.RenderGraph.RenderGraph graph, RGHandle depth,
        RGHandle normal, uint width, uint height, int viewportX, int viewportY,
        uint viewportWidth, uint viewportHeight, Float4x4 invProj, Float4x4 proj, float radius,
        float intensity, uint frameIndex, AoMode mode, AoBudget budget, int debugMode = 0)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((mode == AoMode.Off) || (width == 0) || (height == 0))
        {
            return RGHandle.Invalid;
        }

        // A hot reload rebuilds all four: they share their common shader code, so any change
        // bumps every version at once.
        ulong shaderVersion = ShaderVersion();
        if (shaderVersion != m_pipelineShaderVersion)
        {
            DestroyPipelines();
            _ = RebuildPipelines();
            m_pipelineShaderVersion = shaderVersion;
        }

        if (!m_gtaoPipeline.IsValid || !m_ssaoPipeline.IsValid || !m_blurPipeline.IsValid
            || !m_applyPipeline.IsValid)
        {
            return RGHandle.Invalid;
        }

        Float2 texel = new Float2(1.0f / width, 1.0f / height);

        // The view's rectangle in full-texture uv: the projection maps it, not the whole
        // texture.
        Float2 vpMin = new Float2((float)viewportX / width, (float)viewportY / height);
        Float2 vpSize = new Float2(
            (float)((viewportWidth == 0) ? width : viewportWidth) / width,
            (float)((viewportHeight == 0) ? height : viewportHeight) / height);
        RGHandle raw = graph.CreateTransient("ao.raw", new RGTextureDesc(AoFormat, width, height));
        RGHandle temporary = graph.CreateTransient("ao.tmp",
            new RGTextureDesc(AoFormat, width, height));
        RGHandle blurred = graph.CreateTransient("ao.ao",
            new RGTextureDesc(AoFormat, width, height));

        if (mode == AoMode.GTAO)
        {
            GtaoPush push = new GtaoPush
            {
                InvProj = invProj,
                TexelSize = texel,
                Radius = radius,
                Intensity = intensity,
                ProjScaleY = proj[1, 1],
                FrameMod = (int)(frameIndex & 63),
                DebugMode = debugMode,
                Orthographic = proj.IsOrthographic ? 1 : 0,
                Slices = (int)System.Math.Clamp(budget.GtaoSlices, 1u, 8u),
                Steps = (int)System.Math.Clamp(budget.GtaoSteps, 1u, 16u),
                VpMin = vpMin,
                VpSize = vpSize,
            };

            DeclareGenerate(graph, depth, normal, raw, width, height, m_gtaoPipeline, push);
        }
        else
        {
            SsaoPush push = new SsaoPush
            {
                InvProj = invProj,
                TexelSize = texel,
                ProjXX = proj[0, 0],
                ProjYY = proj[1, 1],

                // The projection's own jitter, so the back projection matches the jittered
                // depth.
                Jitter = Projection.JitterOf(proj),
                Orthographic = proj.IsOrthographic ? 1 : 0,
                Radius = radius,
                Intensity = intensity,
                Bias = 0.05f,

                // The kernel's size.
                SampleCount = (int)System.Math.Clamp(budget.SsaoSamples, 1u, 16u),
                DebugMode = debugMode,
                VpMin = vpMin,
                VpSize = vpSize,
            };

            DeclareGenerate(graph, depth, normal, raw, width, height, m_ssaoPipeline, push);
        }

        // A debug channel is a raw per pixel value, so the blur that would smear it is
        // skipped.
        if (debugMode >= 2)
        {
            return raw;
        }

        // Separable: across, then down.
        DeclareBlur(graph, raw, depth, temporary, width, height, texel, new Float2(1.0f, 0.0f),
            vpMin, vpSize);
        DeclareBlur(graph, temporary, depth, blurred, width, height, texel,
            new Float2(0.0f, 1.0f), vpMin, vpSize);
        return blurred;
    }

    /// Multiplies the occlusion into the scene, into a fresh transient.
    public unsafe RGHandle DeclareApply(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        RGHandle ao, uint width, uint height, float strength)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((width == 0) || (height == 0))
        {
            return hdr;
        }

        RGHandle applied = graph.CreateTransient("ao.applied",
            new RGTextureDesc(HdrFormat, width, height));

        AoApplyPush push = new AoApplyPush
        {
            Strength = strength,

            // The generate passes store the occlusion mirrored against the scene on a backend
            // that flips clip space, so the sample is flipped back here.
            FlipAoY = m_device.NeedsClipSpaceYFlip ? 1.0f : 0.0f,
        };

        _ = graph.AddRenderPass("ao.apply", builder =>
        {
            _ = builder.SetColorTarget(0, applied, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.ReadTexture(hdr);
            _ = builder.ReadTexture(ao);
            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(hdr),
                    graph.GetTextureView(ao), graph.GetTextureGeneration(hdr)
                    ^ unchecked(graph.GetTextureGeneration(ao) * 1099511628211UL));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_applyPipeline);
                encoder.SetBindGroup(0, bindGroup);

                AoApplyPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(AoApplyPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        return applied;
    }

    public void Dispose() => Shutdown();

    /// The estimator pass, for whichever push block the mode uses.
    ///
    /// GENERIC in the push block, where the Beef took a `void*` and a size and copied through
    /// a fixed 128 byte staging buffer: a C# type parameter carries the block itself, so the
    /// pass body owns a copy of the real struct and no byte count travels beside it.
    private unsafe void DeclareGenerate<T>(Diligent.RenderGraph.RenderGraph graph,
        RGHandle depth, RGHandle normal, RGHandle raw, uint width, uint height,
        RenderPipelineHandle pipeline, T push)
        where T : unmanaged
    {
        _ = graph.AddRenderPass("ao.gen", builder =>
        {
            // Cleared to WHITE, which is no occlusion: an unwritten pixel must not
            // darken the scene.
            _ = builder.SetColorTarget(0, raw, LoadOp.Clear, StoreOp.Store, ClearColor.White);
            _ = builder.ReadTexture(depth);
            _ = builder.ReadTexture(normal);
            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(depth),
                    graph.GetTextureView(normal), graph.GetTextureGeneration(depth)
                    ^ unchecked(graph.GetTextureGeneration(normal) * 1099511628211UL));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);

                T constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0, (uint)sizeof(T),
                    Unsafe.AsPointer(ref constants));
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    /// One direction of the bilateral blur, which stops at depth discontinuities so the
    /// occlusion does not bleed across an edge.
    private unsafe void DeclareBlur(Diligent.RenderGraph.RenderGraph graph, RGHandle ao,
        RGHandle depth, RGHandle result, uint width, uint height, Float2 texel,
        Float2 direction, Float2 vpMin, Float2 vpSize)
    {
        AoBlurPush push = new AoBlurPush
        {
            Direction = direction,
            TexelSize = texel,
            VpMin = vpMin,
            VpSize = vpSize,
        };

        _ = graph.AddRenderPass("ao.blur", builder =>
        {
            _ = builder.SetColorTarget(0, result, LoadOp.Clear, StoreOp.Store,
                ClearColor.White);
            _ = builder.ReadTexture(ao);
            _ = builder.ReadTexture(depth);
            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(ao),
                    graph.GetTextureView(depth), graph.GetTextureGeneration(ao)
                    ^ unchecked(graph.GetTextureGeneration(depth) * 14695981039346656037UL));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_blurPipeline);
                encoder.SetBindGroup(0, bindGroup);

                AoBlurPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(AoBlurPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });
    }

    private ulong ShaderVersion() =>
        m_shaders.Version("ao_gtao") + m_shaders.Version("ao_ssao")
        + m_shaders.Version("ao_blur") + m_shaders.Version("ao_apply");

    private bool RebuildPipelines()
    {
        m_gtaoPipeline = MakePipeline("ao_gtao", m_gtaoLayout);
        m_ssaoPipeline = MakePipeline("ao_ssao", m_ssaoLayout);
        m_blurPipeline = MakePipeline("ao_blur", m_blurLayout);
        m_applyPipeline = MakePipeline("ao_apply", m_applyLayout, HdrFormat);

        return m_gtaoPipeline.IsValid && m_ssaoPipeline.IsValid && m_blurPipeline.IsValid
            && m_applyPipeline.IsValid;
    }

    private void DestroyPipelines()
    {
        if (m_gtaoPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_gtaoPipeline);
        }

        if (m_ssaoPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_ssaoPipeline);
        }

        if (m_blurPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_blurPipeline);
        }

        if (m_applyPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_applyPipeline);
        }
    }

    private PipelineLayoutHandle MakePipelineLayout(uint pushSize)
    {
        BindGroupLayoutHandle[] layouts = [m_layout];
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

    private RenderPipelineHandle MakePipeline(string name, PipelineLayoutHandle layout,
        TextureFormat format = AoFormat)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant(name, Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant(name, Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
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
            Layout = layout,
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

    private BindGroupHandle EnsureBindGroup(TextureViewHandle first, TextureViewHandle second,
        ulong generation)
    {
        if (!first.IsValid || !second.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle key = first;
        if (m_bindGroups.TryGetValue(key, out Entry existing))
        {
            if ((existing.Generation == generation) && (existing.Second == second)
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
            BindGroupEntry.TextureEntry(first),
            BindGroupEntry.TextureEntry(second),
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
            Second = second,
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

        DestroyPipelines();

        if (m_gtaoLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_gtaoLayout);
        }

        if (m_ssaoLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_ssaoLayout);
        }

        if (m_blurLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_blurLayout);
        }

        if (m_applyLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_applyLayout);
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
        public TextureViewHandle Second;
        public ulong Generation;
    }
}
