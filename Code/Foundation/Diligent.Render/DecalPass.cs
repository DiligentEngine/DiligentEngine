using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Screen space projected decals: a sticker sprayed onto whatever the depth buffer says is
/// under the box.
///
/// The world position under each pixel is reconstructed from the scene's depth, transformed
/// into the decal's oriented unit box, clipped to it, and the decal's texture alpha blended
/// onto the lit scene. Reading the depth rather than the geometry is what lets a decal land on
/// a skinned mesh as readily as on a wall.
///
/// It runs after the forward and the sky and BEFORE the ambient occlusion and the temporal
/// resolve, so the decals are resolved along with everything else.
///
/// A decal draws a FULLSCREEN triangle rather than its own box: that is robust across a split
/// screen's sub rectangles and has no winding or culling to get wrong, and the box test lives
/// in the fragment shader anyway. The receiving surface's normal, which the angle fade needs,
/// comes from the derivatives of the reconstructed position.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class DecalPass : IDisposable
{
    /// What the scene is, and so what the decals blend into.
    public const TextureFormat HdrFormat = TextureFormat.RGBA16Float;

    /// The ring's capacity across all the frame's views, reserved once.
    private const uint MaxDecalsPerFrame = 256;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly DynamicUniformRing m_decalRing;

    /// One pipeline per sample count: views of one frame can draw decals at different counts,
    /// and each declared pass draws with the pipeline it was declared with.
    private readonly List<PipelineForSamples> m_pipelines = [];

    /// Keyed by the view's handle, which never names another view once its own is destroyed. A
    /// destroyed view's group goes when the next group is made (DropGroupsOfDestroyedViews).
    private readonly Dictionary<TextureViewHandle, BindGroupHandle> m_texBindGroups = [];

    /// This frame's draws, ACROSS all its views. A pass records a range of it, and the ring's
    /// slots are only read once the whole graph executes, so a per view list would be gone by
    /// then and a shared one clobbered.
    private readonly List<Draw> m_draws = [];

    private BindGroupLayoutHandle m_depthLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_uboLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_texLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;

    /// The shader version they were built at (hot reload).
    private ulong m_pipelineShaderVersion;

    private SamplerHandle m_depthSampler = SamplerHandle.Invalid;
    private SamplerHandle m_texSampler = SamplerHandle.Invalid;

    private BindGroupHandle m_uboBindGroup = BindGroupHandle.Invalid;
    private uint m_uboBindGroupGeneration = 0xFFFFFFFF;
    private BindGroupHandle m_depthBindGroup = BindGroupHandle.Invalid;
    private TextureViewHandle m_depthView = TextureViewHandle.Invalid;
    private ulong m_depthGeneration;

    private bool m_reserved;

    public unsafe DecalPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_decalRing = new DynamicUniformRing(device, framesInFlight,
            (sizeof(DecalUniforms) <= 256) ? 256u : 512u,
            BufferUsage.Uniform | BufferUsage.CopyDst, "decal.uniforms");
    }

    public Result Initialize()
    {
        // Group nought is the scene's depth and its sampler; group one the per decal
        // constants, at a dynamic offset; group two the decal's own texture.
        BindGroupLayoutEntry[] depthEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        // The depth is read as DATA through the point sampler, so it is declared unfilterable
        // and that sampler non filtering.
        depthEntries[0].TextureSampleType = TextureSampleType.UnfilterableFloat;
        depthEntries[1].SamplerNonFiltering = true;

        BindGroupLayoutDesc depthLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = depthEntries,
        };

        if (!m_device.CreateBindGroupLayout(depthLayoutDesc).TryGetValue(out m_depthLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry uboEntry = BindGroupLayoutEntry.UniformBuffer(0,
            RHI.ShaderStage.Fragment);
        uboEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry[] uboEntries = [uboEntry];
        BindGroupLayoutDesc uboLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = uboEntries,
        };

        if (!m_device.CreateBindGroupLayout(uboLayoutDesc).TryGetValue(out m_uboLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry[] texEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc texLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = texEntries,
        };

        if (!m_device.CreateBindGroupLayout(texLayoutDesc).TryGetValue(out m_texLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_depthLayout, m_uboLayout, m_texLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_depthSampler = MakeSampler(FilterMode.Nearest);
        m_texSampler = MakeSampler(FilterMode.Linear);
        if (!m_depthSampler.IsValid || !m_texSampler.IsValid)
        {
            return ErrorCode.Unknown;
        }

        // Single sampled up front; other counts as views ask.
        m_pipelineShaderVersion = m_shaders.Version("decal");
        if (!PipelineFor(1).IsValid)
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// Brackets the FRAME, not the view. The ring must not be reset per view: a view records
    /// its own slots but the GPU only reads them once the whole graph executes, so a reset
    /// would leave every view reading the last one's matrix, and the decals would swim.
    public void BeginFrame(uint frameIndex)
    {
        if (!m_reserved)
        {
            m_reserved = m_decalRing.Reserve(MaxDecalsPerFrame);
        }

        m_decalRing.BeginFrame(frameIndex);
        m_draws.Clear();
    }

    public void EndFrame() => m_decalRing.EndFrame();

    /// Blends the scene's decals into one view. The view projection given is this view's own,
    /// jitter and all, since its inverse is what reconstructs the world position.
    public unsafe void DeclareDecals(Diligent.RenderGraph.RenderGraph graph, RGHandle hdr,
        RGHandle depth, ReadOnlySpan<DecalInstance> decals, Float4x4 viewProj, uint width,
        uint height, int viewportX, int viewportY, uint viewportWidth, uint viewportHeight,
        uint samples = 1)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if (decals.IsEmpty || (width == 0) || (height == 0) || !m_decalRing.Buffer.IsValid)
        {
            return;
        }

        uint sampleCount = (samples == 0) ? 1u : samples;

        // The decals draw into the scene's own target, so the pipeline matches its sample
        // count.
        RenderPipelineHandle pipeline = PipelineFor(sampleCount);
        if (!pipeline.IsValid)
        {
            return;
        }

        Float4x4 invViewProj = Inverse(viewProj);
        Float2 invSize = new Float2(1.0f / width, 1.0f / height);

        int first = m_draws.Count;
        foreach (DecalInstance decal in decals)
        {
            if (!decal.Texture.IsValid)
            {
                continue;
            }

            DynamicUniformRange range = m_decalRing.Allocate();
            if (!range.Ok)
            {
                break;
            }

            DecalUniforms uniforms = new DecalUniforms
            {
                World = decal.World,
                InvWorld = Inverse(decal.World),
                InvViewProj = invViewProj,
                Color = new Float4(decal.Color.R, decal.Color.G, decal.Color.B,
                    decal.Color.A),
                InvTargetSize = invSize,
                FadeStartCos = Cos(decal.FadeStart),
                FadeEndCos = Cos(decal.FadeEnd),

                // The vertical correction: under a negative viewport the emitted coordinates
                // already land on the right pixel, so the interpolant passes through
                // untouched; a flipped target mirrors it, and the negative sign un-mirrors it.
                YFlip = m_device.NeedsClipSpaceYFlip ? -1.0f : 1.0f,
            };

            *(DecalUniforms*)range.Ptr = uniforms;

            m_draws.Add(new Draw
            {
                Offset = range.ByteOffset,
                Texture = decal.Texture,
            });
        }

        int count = m_draws.Count - first;
        if (count == 0)
        {
            return;
        }

        BindGroupHandle uboBindGroup = EnsureUboBindGroup();

        _ = graph.AddRenderPass("decal", builder =>
        {
            _ = builder.SetColorTarget(0, hdr, LoadOp.Load, StoreOp.Store, ClearColor.Black);
            _ = builder.ReadTexture(depth);

            // The view's own sub rectangle, matching the forward and the sky, so the
            // fullscreen triangle's coordinates line up with the geometry's at each pixel.
            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                BindGroupHandle depthBindGroup = EnsureDepthBindGroup(
                    graph.GetTextureView(depth), graph.GetTextureGeneration(depth));
                if (!depthBindGroup.IsValid || !uboBindGroup.IsValid)
                {
                    return;
                }

                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, depthBindGroup);

                for (int i = first; i < first + count; i++)
                {
                    BindGroupHandle texBindGroup = EnsureTextureBindGroup(m_draws[i].Texture);
                    if (!texBindGroup.IsValid)
                    {
                        continue;
                    }

                    ReadOnlySpan<uint> dynamicOffsets = [m_draws[i].Offset];
                    encoder.SetBindGroup(1, uboBindGroup, dynamicOffsets);
                    encoder.SetBindGroup(2, texBindGroup);
                    encoder.Draw(3, 1, 0, 0);
                }
            });
        });
    }

    public void Dispose()
    {
        Shutdown();
        m_decalRing.Dispose();
    }

    private SamplerHandle MakeSampler(FilterMode filter)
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
            return SamplerHandle.Invalid;
        }

        return sampler;
    }

    private RenderPipelineHandle PipelineFor(uint samples)
    {
        ulong shaderVersion = m_shaders.Version("decal");
        if (shaderVersion != m_pipelineShaderVersion)
        {
            // A reload, which lands between frames: each count's pipeline is rebuilt as it is
            // asked for. The device keeps the old ones while frames in flight use them.
            DestroyPipelines();
            m_pipelineShaderVersion = shaderVersion;
        }

        foreach (PipelineForSamples cached in CollectionsMarshal.AsSpan(m_pipelines))
        {
            if (cached.Samples == samples)
            {
                return cached.Handle;
            }
        }

        RenderPipelineHandle made = MakePipeline(samples);
        if (made.IsValid)
        {
            m_pipelines.Add(new PipelineForSamples
            {
                Samples = samples,
                Handle = made,
            });
        }

        return made;
    }

    private void DestroyPipelines()
    {
        Span<PipelineForSamples> cached = CollectionsMarshal.AsSpan(m_pipelines);
        for (int i = 0; i < cached.Length; i++)
        {
            m_device.DestroyRenderPipeline(ref cached[i].Handle);
        }

        m_pipelines.Clear();
    }

    private RenderPipelineHandle MakePipeline(uint samples)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("decal", Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("decal",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = HdrFormat,
                Blend = BlendState.AlphaBlend,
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
            Label = "decal",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;

        // A fullscreen triangle, with no depth attachment of its own.
        desc.Primitive.CullMode = CullMode.None;
        desc.Multisample.Count = samples;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    /// One group over the whole ring, the decal chosen by a dynamic offset. It is only rebuilt
    /// when the ring itself is reallocated; the device keeps the old set while a frame in
    /// flight uses it.
    private BindGroupHandle EnsureUboBindGroup()
    {
        uint generation = m_decalRing.Generation;
        if (m_uboBindGroup.IsValid && (m_uboBindGroupGeneration == generation))
        {
            return m_uboBindGroup;
        }

        if (m_uboBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_uboBindGroup);
        }

        if (!m_decalRing.Buffer.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_decalRing.Buffer, 0, m_decalRing.SlotSize),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_uboLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_uboBindGroup = bindGroup;
        m_uboBindGroupGeneration = generation;
        return m_uboBindGroup;
    }

    /// Keyed by the view AND its generation: the depth transient is aliased and recreated. A
    /// replaced set is destroyed, the device keeping it while a frame in flight uses it.
    private BindGroupHandle EnsureDepthBindGroup(TextureViewHandle depth, ulong generation)
    {
        if (!depth.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_depthBindGroup.IsValid && (m_depthView == depth)
            && (m_depthGeneration == generation))
        {
            return m_depthBindGroup;
        }

        if (m_depthBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_depthBindGroup);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(depth),
            BindGroupEntry.SamplerEntry(m_depthSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_depthLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_depthBindGroup = bindGroup;
        m_depthView = depth;
        m_depthGeneration = generation;
        return m_depthBindGroup;
    }

    private BindGroupHandle EnsureTextureBindGroup(TextureViewHandle texture)
    {
        if (!texture.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_texBindGroups.TryGetValue(texture, out BindGroupHandle existing))
        {
            return existing;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(texture),
            BindGroupEntry.SamplerEntry(m_texSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_texLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        BindGroups.DropGroupsOfDestroyedViews(m_device, m_texBindGroups);
        m_texBindGroups[texture] = bindGroup;
        return bindGroup;
    }

    private void Shutdown()
    {
        // Through a copy of each handle, where the Beef destroyed through the iterator's ref:
        // a C# dictionary hands out no ref to a value, and the map is cleared straight after.
        foreach (BindGroupHandle value in m_texBindGroups.Values)
        {
            BindGroupHandle group = value;
            if (group.IsValid)
            {
                m_device.DestroyBindGroup(ref group);
            }
        }

        m_texBindGroups.Clear();

        if (m_depthBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_depthBindGroup);
        }

        if (m_uboBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_uboBindGroup);
        }

        DestroyPipelines();
        if (m_texSampler.IsValid)
        {
            m_device.DestroySampler(ref m_texSampler);
        }

        if (m_depthSampler.IsValid)
        {
            m_device.DestroySampler(ref m_depthSampler);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_texLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_texLayout);
        }

        if (m_uboLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_uboLayout);
        }

        if (m_depthLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_depthLayout);
        }
    }

    private struct Draw
    {
        public uint Offset;
        public TextureViewHandle Texture;
    }

    /// One sample count's pipeline.
    private struct PipelineForSamples
    {
        public uint Samples;
        public RenderPipelineHandle Handle;
    }
}
