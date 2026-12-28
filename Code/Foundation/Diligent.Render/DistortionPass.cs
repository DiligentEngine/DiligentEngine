using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Bends the lit image by the view's distortion offsets: one full screen pass, declared only
/// when the view has something that distorts (ForwardPass.DeclareDistortion answers the
/// offsets, or nothing).
///
/// After the blended pass and before bloom and the tone map, so the bent picture holds the
/// blended work and is still in high range for the passes after it.
public sealed class DistortionPass : IDisposable
{
    /// Matches the scene's own.
    private const TextureFormat HdrFormat = TextureFormat.RGBA16Float;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    /// Keyed by the scene image's view, with the others and the combined generation beside it.
    /// The graph ALIASES its transients, so a cache on one handle alone thrashes mid frame; a
    /// replaced group is destroyed, and the device keeps it while the frame that used it is in
    /// flight.
    private readonly Dictionary<TextureViewHandle, Entry> m_bindGroups = [];

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ulong m_pipelineShaderVersion;

    private SamplerHandle m_linearSampler = SamplerHandle.Invalid;
    private SamplerHandle m_pointSampler = SamplerHandle.Invalid;

    public DistortionPass(IDevice device, ShaderSystem shaders)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(shaders);

        m_device = device;
        m_shaders = shaders;
    }

    public unsafe Result Initialize()
    {
        // The scene sampled linearly, so a fraction of a pixel of offset moves the picture
        // smoothly; the offsets and the depth sampled by point, and declared unfilterable, as
        // one backend requires for a depth.
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(1, RHI.ShaderStage.Fragment),
        ];
        entries[1].TextureSampleType = TextureSampleType.UnfilterableFloat;
        entries[2].TextureSampleType = TextureSampleType.UnfilterableFloat;
        entries[4].SamplerNonFiltering = true;

        if (!m_device.CreateBindGroupLayout(new BindGroupLayoutDesc { Entries = entries })
            .TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = new BindGroupLayoutHandle[] { m_layout },
            PushConstantRanges = new PushConstantRange[]
            {
                new PushConstantRange
                {
                    Stages = RHI.ShaderStage.Fragment,
                    Offset = 0,
                    Size = (uint)sizeof(DistortionApplyPush),
                },
            },
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(
            out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        if (!m_device.CreateSampler(new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "distortion.linear",
        }).TryGetValue(out m_linearSampler))
        {
            return ErrorCode.Unknown;
        }

        // Nearest THROUGHOUT, the mip filter included: a linear mip filter counts as filtering,
        // which an unfilterable binding refuses.
        if (!m_device.CreateSampler(new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "distortion.point",
        }).TryGetValue(out m_pointSampler))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = MakePipeline();
        if (!m_pipeline.IsValid)
        {
            return ErrorCode.Unknown;
        }

        m_pipelineShaderVersion = ShaderVersion();
        return Result.Ok;
    }

    /// Bends `scene` by `offsets` into a fresh image of its size, which it answers. `depth` is
    /// the single sampled scene depth the offsets were drawn against. The viewport is the
    /// view's rectangle of the width x height images.
    public unsafe RGHandle DeclareApply(Diligent.RenderGraph.RenderGraph graph, RGHandle scene,
        RGHandle offsets, RGHandle depth, uint width, uint height, int viewportX, int viewportY,
        uint viewportWidth, uint viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if ((width == 0) || (height == 0) || !offsets.IsValid)
        {
            return scene;
        }

        if (ShaderVersion() != m_pipelineShaderVersion)
        {
            if (m_pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_pipeline);
            }

            m_pipeline = MakePipeline();
            m_pipelineShaderVersion = ShaderVersion();
        }

        if (!m_pipeline.IsValid)
        {
            return scene;
        }

        RGHandle bent = graph.CreateTransient("distortion.applied",
            new RGTextureDesc(HdrFormat, width, height));

        // Half a texel inside the view's rectangle, so a linear sample at its edge does not
        // blend in a neighbour's.
        Float2 texel = new Float2(1.0f / width, 1.0f / height);
        DistortionApplyPush push = new DistortionApplyPush
        {
            ViewportMin = new Float2((viewportX * texel.X) + (0.5f * texel.X),
                (viewportY * texel.Y) + (0.5f * texel.Y)),
            ViewportMax = new Float2(((viewportX + viewportWidth) * texel.X) - (0.5f * texel.X),
                ((viewportY + viewportHeight) * texel.Y) - (0.5f * texel.Y)),
        };

        _ = graph.AddRenderPass("distortion.apply", builder =>
        {
            _ = builder.SetColorTarget(0, bent, LoadOp.Clear, StoreOp.Store, ClearColor.Black);
            _ = builder.ReadTexture(scene);
            _ = builder.ReadTexture(offsets);
            _ = builder.ReadTexture(depth);
            _ = builder.SetViewport(0, 0, width, height);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle bindGroup = EnsureBindGroup(graph.GetTextureView(scene),
                    graph.GetTextureView(offsets), graph.GetTextureView(depth),
                    graph.GetTextureGeneration(scene)
                    ^ unchecked(graph.GetTextureGeneration(offsets) * 1099511628211UL)
                    ^ unchecked(graph.GetTextureGeneration(depth) * 14695981039346656037UL));
                if (!bindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(m_pipeline);
                encoder.SetBindGroup(0, bindGroup);

                DistortionApplyPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Fragment, 0,
                    (uint)sizeof(DistortionApplyPush), &constants);
                encoder.Draw(3, 1, 0, 0);
            });
        });

        return bent;
    }

    public void Dispose()
    {
        // Through a copy of each entry: a dictionary hands out no ref to a value, and the map
        // is cleared straight after.
        foreach (Entry value in m_bindGroups.Values)
        {
            Entry entry = value;
            if (entry.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref entry.BindGroup);
            }
        }

        m_bindGroups.Clear();

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_linearSampler.IsValid)
        {
            m_device.DestroySampler(ref m_linearSampler);
        }

        if (m_pointSampler.IsValid)
        {
            m_device.DestroySampler(ref m_pointSampler);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    private ulong ShaderVersion() => m_shaders.Version("distortion_apply");

    private RenderPipelineHandle MakePipeline()
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("distortion_apply",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("distortion_apply",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = new ColorTargetState[] { new ColorTargetState { Format = HdrFormat } },
            },
            Label = "distortion_apply",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        return m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline)
            ? pipeline : RenderPipelineHandle.Invalid;
    }

    private BindGroupHandle EnsureBindGroup(TextureViewHandle scene, TextureViewHandle offsets,
        TextureViewHandle depth, ulong generation)
    {
        if (!scene.IsValid || !offsets.IsValid || !depth.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_bindGroups.TryGetValue(scene, out Entry existing))
        {
            if ((existing.Generation == generation) && (existing.Offsets == offsets)
                && (existing.Depth == depth) && existing.BindGroup.IsValid)
            {
                return existing.BindGroup;
            }

            if (existing.BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref existing.BindGroup);
            }

            _ = m_bindGroups.Remove(scene);
        }

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_layout,
            Entries = new BindGroupEntry[]
            {
                BindGroupEntry.TextureEntry(scene),
                BindGroupEntry.TextureEntry(offsets),
                BindGroupEntry.TextureEntry(depth),
                BindGroupEntry.SamplerEntry(m_linearSampler),
                BindGroupEntry.SamplerEntry(m_pointSampler),
            },
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_bindGroups[scene] = new Entry
        {
            BindGroup = bindGroup,
            Offsets = offsets,
            Depth = depth,
            Generation = generation,
        };

        return bindGroup;
    }

    private struct Entry
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle Offsets;
        public TextureViewHandle Depth;
        public ulong Generation;
    }
}
