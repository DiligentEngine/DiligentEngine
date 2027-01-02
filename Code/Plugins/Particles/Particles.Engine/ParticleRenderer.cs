namespace Particles;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Shaders;
using static Diligent.Core.Math;

/// Draws particles: batched billboards, and trail ribbons.
///
/// Both kinds ride ONE renderer id and are told apart by their kind, which is what keeps a
/// second copy of this whole pipeline set from existing for what is a branch.
///
/// Particles register for the TRANSPARENT category, so they interleave with transparent meshes
/// by depth in the blended forward pass: depth tested against the scene but never written, and
/// never culled.
///
/// A BATCH is one draw item holding many instances, unlike the sprite path's item per sprite.
/// A particle count would otherwise flood the draw list's sort.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class ParticleRenderer : Renderer, IDisposable
{
    /// The view ring's start; it grows to the views a frame has.
    private const uint MinViews = 8;

    /// Two matrices and a vector, padded up to the dynamic uniform alignment.
    private const ulong ViewSlotSize = 256;

    /// The identity index buffer's cap, which is the largest single ribbon.
    private const uint TrailMaxIndices = 262144;

    /// The soft dot's edge, in pixels.
    private const uint DotSize = 64;

    /// The ring sizing's chunk.
    private const uint Chunk = 8192;

    private static readonly ushort[] Categories =
        [RenderCategories.Transparent, RenderCategories.Distortion];

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly DynamicUniformRing m_instanceRing;
    private readonly DynamicUniformRing m_trailRing;
    private readonly DynamicUniformRing m_trailDistortionRing;
    private readonly ViewUniformRing m_viewRing;

    /// Keyed by the view's handle, which never names another view once its own is destroyed. A
    /// destroyed view's group goes when the next group is made (DropGroupsOfDestroyedViews).
    private readonly Dictionary<TextureViewHandle, BindGroupHandle> m_texBindGroups = [];

    /// This frame's scene depth groups.
    private readonly List<BindGroupHandle> m_depthGroups = [];

    /// One per blend mode and colour format (PipelineSlot).
    private readonly List<ParticlePipelineEntry> m_billboard = [];

    private readonly List<ParticlePipelineEntry> m_trail = [];

    private BindGroupLayoutHandle m_viewLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_texLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_depthLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_trailPipelineLayout = PipelineLayoutHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_trailIndexBuffer = BufferHandle.Invalid;

    /// The fallback: a soft radial dot, so an untextured particle reads as a glowing spark
    /// rather than a hard square.
    private TextureHandle m_whiteTexture = TextureHandle.Invalid;

    private TextureViewHandle m_whiteView = TextureViewHandle.Invalid;

    private BindGroupHandle m_viewBindGroup = BindGroupHandle.Invalid;
    private uint m_viewBindGroupGeneration = 0xFFFFFFFF;

    private TextureFormat m_depthFormat = TextureFormat.Depth32Float;

    // The ring sizing: a batch is one ITEM holding many INSTANCES, and every system allocates
    // from the one ring within a frame, since the cursor only resets at the frame's end. So
    // the size follows the frame's SUM rather than its largest single system, or the systems
    // later in the sorted list fail to allocate and simply vanish.
    private uint m_frameInstances;
    private uint m_frameTrailVertices;
    private uint m_maxInstancesSeen;
    private uint m_maxTrailVerticesSeen;

    public ParticleRenderer(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_instanceRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<ParticleBillboardInstance>(),
            BufferUsage.Vertex | BufferUsage.CopyDst, "particle.instances");
        m_trailRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<TrailVertex>(), BufferUsage.Vertex | BufferUsage.CopyDst,
            "particle.trailverts");
        m_trailDistortionRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<TrailDistortion>(), BufferUsage.Vertex | BufferUsage.CopyDst,
            "particle.traildistortion");
        m_viewRing = new ViewUniformRing(device, framesInFlight, ViewSlotSize, MinViews,
            "particle.view");
    }

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    /// View slots the ring holds per frame, and those this frame took.
    public uint ViewSlotsPerFrame => m_viewRing.SlotsPerFrame;

    public uint ViewSlotsUsed => m_viewRing.FrameSlots;

    public unsafe Result Initialize()
    {
        // Group nought is the view's constants at a dynamic offset, group one the texture and
        // its sampler, and group two the opaque scene depth the soft fade reads.
        BindGroupLayoutEntry viewEntry = BindGroupLayoutEntry.UniformBuffer(0,
            Diligent.RHI.ShaderStage.Vertex | Diligent.RHI.ShaderStage.Fragment);
        viewEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry[] viewLayoutEntries = [viewEntry];
        BindGroupLayoutDesc viewLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = viewLayoutEntries,
        };

        if (!m_device.CreateBindGroupLayout(viewLayoutDesc).TryGetValue(out m_viewLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry[] texLayoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, Diligent.RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc texLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = texLayoutEntries,
        };

        if (!m_device.CreateBindGroupLayout(texLayoutDesc).TryGetValue(out m_texLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry depthEntry =
            BindGroupLayoutEntry.SampledTexture(0, Diligent.RHI.ShaderStage.Fragment);

        // The DEPTH view is read as data rather than filtered. The web backend needs saying
        // so; the others ignore it.
        depthEntry.TextureSampleType = TextureSampleType.UnfilterableFloat;

        BindGroupLayoutEntry[] depthLayoutEntries = [depthEntry];
        BindGroupLayoutDesc depthLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = depthLayoutEntries,
        };

        if (!m_device.CreateBindGroupLayout(depthLayoutDesc).TryGetValue(out m_depthLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_viewLayout, m_texLayout, m_depthLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        // The ribbons carry no depth set, so they get their own two group layout.
        BindGroupLayoutHandle[] trailLayouts = [m_viewLayout, m_texLayout];
        PipelineLayoutDesc trailLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = trailLayouts,
        };

        if (!m_device.CreatePipelineLayout(trailLayoutDesc)
            .TryGetValue(out m_trailPipelineLayout))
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
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        if (CreateQuadIndices().IsError || CreateTrailIndices().IsError
            || CreateSoftDot().IsError)
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    public override void PrepareFrame(uint maxDraws, uint frameIndex)
    {
        // Rounded up in chunks. A frame that needs more than this grows the ring before its
        // first write (Resolve's MakeRoom).
        uint rounded = ((m_maxInstancesSeen + Chunk - 1) / Chunk) * Chunk;
        uint want = (maxDraws > rounded) ? maxDraws : rounded;
        _ = m_instanceRing.Reserve((want == 0) ? 1 : want);

        uint trailWant = ((m_maxTrailVerticesSeen + Chunk - 1) / Chunk) * Chunk;
        _ = m_trailRing.Reserve((trailWant == 0) ? 1 : trailWant);

        m_instanceRing.BeginFrame(frameIndex);
        m_trailRing.BeginFrame(frameIndex);
        m_trailDistortionRing.BeginFrame(frameIndex);

        // A slot per view, grown to the views a frame has.
        _ = m_viewRing.BeginFrame(frameIndex);

        m_frameInstances = 0;
        m_frameTrailVertices = 0;

        // Last frame's scene depth groups: the device keeps them while that frame runs.
        for (int i = 0; i < m_depthGroups.Count; i++)
        {
            BindGroupHandle group = m_depthGroups[i];
            m_device.DestroyBindGroup(ref group);
        }

        m_depthGroups.Clear();
    }

    public override unsafe void Resolve(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws)
    {
        ArgumentNullException.ThrowIfNull(outDraws);

        if (items.IsEmpty)
        {
            return;
        }

        // Match the blended pass's own depth attachment, which the pipeline must agree with.
        m_depthFormat = context.DepthFormat;

        BindGroupHandle viewBindGroup = EnsureViewBindGroup();
        if (!viewBindGroup.IsValid)
        {
            return;
        }

        Float4x4 projection = (context.View != null)
            ? context.View.Camera.Projection
            : Float4x4.Identity();

        GpuParticleView viewUniforms = new GpuParticleView
        {
            ViewProj = context.ViewProj,
            View = context.ViewMatrix,

            // The projection's depth terms (M[2][3] is nought for an orthographic projection,
            // which the shader linearizes as such).
            ProjZScale = projection[2, 2],
            ProjZOffset = projection[3, 2],
            ProjWScale = projection[2, 3],
        };

        // Once a frame per view, however many runs it resolves.
        if (!m_viewRing.SlotFor(&viewUniforms, (uint)Unsafe.SizeOf<GpuParticleView>(),
            out uint viewOffset))
        {
            return;
        }

        // The scene depth the soft fade reads. The transparent pass hands over the opaque
        // depth already in a readable state; with none, the fallback stands in so the set is
        // still complete and the shader simply finds nothing to fade against.
        BindGroupHandle depthBindGroup = AcquireDepthBindGroup(
            context.SceneDepthView.IsValid ? context.SceneDepthView : m_whiteView);
        if (!depthBindGroup.IsValid)
        {
            return;
        }

        // Room for this view's instances and trail vertices before the first write: the rings
        // are sized from earlier frames, so the frame a scene first shows (or grows) its
        // particles would otherwise lose them while the rings catch up. Only a ring nothing has
        // written this frame can grow (a second view's need waits for the next frame).
        uint instances = 0;
        uint trailVertices = 0;
        uint distortingTrails = 0;
        foreach (DrawItem item in items)
        {
            ParticleRenderDataBase data = (ParticleRenderDataBase)item.Data!;
            if (data.ParticleKind == 1)
            {
                ParticleTrailRenderData trail = (ParticleTrailRenderData)data;
                uint vertices = trail.VertexCount;
                trailVertices += (vertices < TrailMaxIndices) ? vertices : TrailMaxIndices;
                distortingTrails += (trail.Blend == ParticleBlendMode.Distortion) ? 1u : 0u;
            }
            else
            {
                instances += ((ParticleBillboardRenderData)data).Count;
            }
        }

        if (instances > 0)
        {
            _ = m_instanceRing.MakeRoom(((instances + Chunk - 1) / Chunk) * Chunk);
        }

        if (trailVertices > 0)
        {
            _ = m_trailRing.MakeRoom(((trailVertices + Chunk - 1) / Chunk) * Chunk);
        }

        if (distortingTrails > 0)
        {
            _ = m_trailDistortionRing.MakeRoom(distortingTrails);
        }

        int i = 0;
        while (i < items.Length)
        {
            ParticleRenderDataBase head = (ParticleRenderDataBase)items[i].Data!;

            if (head.ParticleKind == 1)
            {
                EmitTrailDraw(context, (ParticleTrailRenderData)head, viewBindGroup, viewOffset,
                    outDraws);
                i++;
                continue;
            }

            // Consecutive billboards sharing a texture and a blend mode fuse into one
            // instanced draw.
            ParticleBillboardRenderData batch = (ParticleBillboardRenderData)head;
            int j = i + 1;
            uint total = batch.Count;
            while (j < items.Length)
            {
                ParticleRenderDataBase next = (ParticleRenderDataBase)items[j].Data!;
                if (next.ParticleKind != 0)
                {
                    break;
                }

                ParticleBillboardRenderData candidate = (ParticleBillboardRenderData)next;
                if ((candidate.Texture != batch.Texture) || (candidate.Blend != batch.Blend))
                {
                    break;
                }

                total += candidate.Count;
                j++;
            }

            if (total > 0)
            {
                EmitBillboardDraw(context, items, i, j, total, batch, viewBindGroup, viewOffset,
                    depthBindGroup, outDraws);
            }

            i = j;
        }
    }

    public override void FinishFrame()
    {
        m_maxInstancesSeen = (m_frameInstances > m_maxInstancesSeen)
            ? m_frameInstances
            : m_maxInstancesSeen;
        m_maxTrailVerticesSeen = (m_frameTrailVertices > m_maxTrailVerticesSeen)
            ? m_frameTrailVertices
            : m_maxTrailVerticesSeen;

        m_instanceRing.EndFrame();
        m_trailRing.EndFrame();
        m_trailDistortionRing.EndFrame();
        m_viewRing.EndFrame();
    }

    public void Dispose()
    {
        Shutdown();
        m_instanceRing.Dispose();
        m_trailRing.Dispose();
        m_trailDistortionRing.Dispose();
        m_viewRing.Dispose();
    }

    /// Additive weights the source by its alpha rather than adding it plainly: an un
    /// premultiplied soft dot still reads as a glow instead of blowing out.
    private static BlendState BlendFor(ParticleBlendMode mode)
    {
        switch (mode)
        {
            case ParticleBlendMode.Additive:
                return BlendState.AlphaAdditive;

            case ParticleBlendMode.Premultiplied:
                return BlendState.PremultipliedAlpha;

            case ParticleBlendMode.Multiply:
                return BlendState.Multiply;

            // Offsets add, so overlapping distortions sum in any order; the alpha keeps the
            // nearest one's depth.
            case ParticleBlendMode.Distortion:
                return BlendState.AdditiveMaxAlpha;

            default:
                return BlendState.AlphaBlend;
        }
    }

    /// The pixel shader a blend mode draws with: multiply has its own, which leaves the scene
    /// alone where the particle is clear (the Multiply blend multiplies by whatever it outputs),
    /// distortion has its own, which writes an offset rather than a colour, and premultiplied has
    /// its own, which encodes the colour rather than the colour times its alpha when the pass
    /// blends encoded.
    private static string PixelShaderFor(string shader, ParticleBlendMode mode) => mode switch
    {
        ParticleBlendMode.Multiply => shader + "_multiply",
        ParticleBlendMode.Premultiplied => shader + "_premultiplied",
        ParticleBlendMode.Distortion => shader + "_distortion",
        _ => shader,
    };

    /// The vertex stage a blend mode draws with: distortion's hands its pixel shader what it
    /// needs to measure an offset on the screen.
    private static string VertexShaderFor(string shader, ParticleBlendMode mode) =>
        (mode == ParticleBlendMode.Distortion) ? shader + "_distortion" : shader;

    private static string BlendLabel(ParticleBlendMode mode) => mode switch
    {
        ParticleBlendMode.Additive => "particle.additive",
        ParticleBlendMode.Premultiplied => "particle.premultiplied",
        ParticleBlendMode.Multiply => "particle.multiply",
        ParticleBlendMode.Distortion => "particle.distortion",
        _ => "particle.alpha",
    };

    private unsafe void EmitBillboardDraw(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, int first, int last, uint total,
        ParticleBillboardRenderData head, BindGroupHandle viewBindGroup, uint viewOffset,
        BindGroupHandle depthBindGroup, List<ResolvedDraw> outDraws)
    {
        // The frame's SUM is what sizes the ring next frame.
        m_frameInstances += total;

        DynamicUniformRange range = m_instanceRing.AllocateRange(total);
        if (!range.Ok)
        {
            return;
        }

        Span<ParticleBillboardInstance> destination =
            new Span<ParticleBillboardInstance>(range.Ptr, (int)total);
        int written = 0;
        for (int k = first; k < last; k++)
        {
            ParticleBillboardRenderData batch = (ParticleBillboardRenderData)items[k].Data!;
            if ((batch.Count == 0) || batch.Instances.IsEmpty)
            {
                continue;
            }

            Span<ParticleBillboardInstance> run = destination.Slice(written, (int)batch.Count);
            batch.Instances.Span[..(int)batch.Count].CopyTo(run);
            if (batch.Blend == ParticleBlendMode.Distortion)
            {
                FillDistortion(run, batch.Distortion, context.TimeSeconds);
            }

            written += (int)batch.Count;
        }

        if (written == 0)
        {
            return;
        }

        RenderPipelineHandle pso = EnsurePipeline(context.ColorFormat, head.Blend,
            Encodes(context, head.Blend));
        BindGroupHandle texBindGroup = EnsureTextureBindGroup(
            head.Texture.IsValid ? head.Texture : m_whiteView);
        if (!pso.IsValid || !texBindGroup.IsValid)
        {
            return;
        }

        outDraws.Add(new ResolvedDraw
        {
            Pso = pso,
            ViewSet = viewBindGroup,
            ViewDynamic = true,
            ViewOffset = viewOffset,
            DrawSet = texBindGroup,
            MaterialSet = depthBindGroup,
            VertexBuffer0 = m_instanceRing.Buffer,
            VertexOffset0 = range.ByteOffset,
            IndexBuffer = m_indexBuffer,
            IndexFormat = IndexFormat.UInt16,
            IndexCount = 6,
            InstanceCount = (uint)written,
        });
    }

    /// Writes a system's distortion into its instances as they go up, each system's own, so
    /// distorting systems sharing a texture still draw together.
    private static void FillDistortion(Span<ParticleBillboardInstance> run, Distortion distortion,
        float seconds)
    {
        float shape = (float)distortion.Shape;
        Float2 slid = distortion.SlidAt(seconds);
        for (int n = 0; n < run.Length; n++)
        {
            ref ParticleBillboardInstance instance = ref run[n];
            instance.DistortionShape = shape;
            instance.DistortionScroll = slid;
            instance.DistortionStrength = distortion.Strength;
            instance.DistortionRadius = distortion.Radius;
            instance.DistortionWidth = distortion.Width;
        }
    }

    /// One system's ribbon: upload its already oriented vertices and draw them as a triangle
    /// list through the identity index buffer, a resolved draw always being indexed.
    private unsafe void EmitTrailDraw(RenderRecordContext context,
        ParticleTrailRenderData batch, BindGroupHandle viewBindGroup, uint viewOffset,
        List<ResolvedDraw> outDraws)
    {
        if ((batch.VertexCount == 0) || batch.Vertices.IsEmpty)
        {
            return;
        }

        uint count = (batch.VertexCount < TrailMaxIndices)
            ? batch.VertexCount
            : TrailMaxIndices;
        m_frameTrailVertices += count;

        DynamicUniformRange range = m_trailRing.AllocateRange(count);
        if (!range.Ok)
        {
            return;
        }

        batch.Vertices.Span[..(int)count].CopyTo(new Span<TrailVertex>(range.Ptr, (int)count));

        RenderPipelineHandle pso = EnsureTrailPipeline(context.ColorFormat, batch.Blend,
            Encodes(context, batch.Blend));
        BindGroupHandle texBindGroup = EnsureTextureBindGroup(
            batch.Texture.IsValid ? batch.Texture : m_whiteView);
        if (!pso.IsValid || !texBindGroup.IsValid)
        {
            return;
        }

        ResolvedDraw draw = new ResolvedDraw
        {
            Pso = pso,
            ViewSet = viewBindGroup,
            ViewDynamic = true,
            ViewOffset = viewOffset,
            DrawSet = texBindGroup,
            VertexBuffer0 = m_trailRing.Buffer,
            VertexOffset0 = range.ByteOffset,
            IndexBuffer = m_trailIndexBuffer,
            IndexFormat = IndexFormat.UInt32,
            IndexCount = count,
            InstanceCount = 1,
        };

        // A distorting ribbon's settings ride a second stream at the instance rate, read once
        // by its single instance.
        if (batch.Blend == ParticleBlendMode.Distortion)
        {
            DynamicUniformRange settings = m_trailDistortionRing.AllocateRange(1);
            if (!settings.Ok)
            {
                return;
            }

            *(TrailDistortion*)settings.Ptr = new TrailDistortion
            {
                Strength = batch.Distortion.Strength,
                Slid = batch.Distortion.SlidAt(context.TimeSeconds),
            };
            draw.VertexBuffer1 = m_trailDistortionRing.Buffer;
            draw.VertexOffset1 = settings.ByteOffset;
        }

        outDraws.Add(draw);
    }

    private BindGroupHandle EnsureViewBindGroup()
    {
        uint generation = m_viewRing.Generation;
        if (m_viewBindGroup.IsValid && (m_viewBindGroupGeneration == generation))
        {
            return m_viewBindGroup;
        }

        // The ring grew: a frame in flight may still use the old group, which the device keeps.
        if (m_viewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_viewBindGroup);
        }

        if (!m_viewRing.Buffer.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] viewEntries =
            [BindGroupEntry.BufferEntry(m_viewRing.Buffer, 0, ViewSlotSize)];
        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_viewLayout,
            Entries = viewEntries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_viewBindGroup = bindGroup;
        m_viewBindGroupGeneration = generation;
        return m_viewBindGroup;
    }

    /// A FRESH group over the scene depth each resolve, destroyed at the next frame's start
    /// (the device keeps it while this frame runs). One group a resolve is cheap.
    private BindGroupHandle AcquireDepthBindGroup(TextureViewHandle depth)
    {
        if (!depth.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] depthEntries = [BindGroupEntry.TextureEntry(depth)];
        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_depthLayout,
            Entries = depthEntries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_depthGroups.Add(bindGroup);
        return bindGroup;
    }

    private BindGroupHandle EnsureTextureBindGroup(TextureViewHandle texture)
    {
        if (!texture.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_texBindGroups.TryGetValue(texture, out BindGroupHandle found))
        {
            return found;
        }

        BindGroupEntry[] texEntries =
        [
            BindGroupEntry.TextureEntry(texture),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_texLayout,
            Entries = texEntries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        BindGroups.DropGroupsOfDestroyedViews(m_device, m_texBindGroups);
        m_texBindGroups[texture] = bindGroup;
        return bindGroup;
    }

    /// Whether a draw writes encoded colour: in a pass that blends encoded, every mode but
    /// distortion, whose offsets are not a colour.
    private static bool Encodes(RenderRecordContext context, ParticleBlendMode mode) =>
        context.EncodedTarget && (mode != ParticleBlendMode.Distortion);

    private RenderPipelineHandle EnsurePipeline(TextureFormat colorFormat,
        ParticleBlendMode mode, bool encoded)
    {
        ref ParticlePipelineEntry entry = ref PipelineSlot(m_billboard, colorFormat, mode, encoded);

        // A reload bumps the version, which is what rebuilds a stale pipeline.
        string vertexShader = VertexShaderFor("particle", mode);
        string pixelShader = PixelShaderFor("particle", mode);
        ulong shaderVersion = m_shaders.Version(vertexShader) + m_shaders.Version(pixelShader);
        if (entry.Pso.IsValid && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pso;
        }

        if (entry.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pso);
        }

        ShaderModuleHandle vs = m_shaders.GetVariant(vertexShader,
            Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle ps = m_shaders.GetVariant(pixelShader,
            Diligent.Shaders.ShaderStage.Fragment,
            encoded ? ShaderFlags.EncodedOutput : ShaderFlags.None);
        if (!vs.IsValid || !ps.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        // Seven float4s, each carrying four of ParticleBillboardInstance's named fields (its
        // layout test); particle_common.hlsli unpacks them by name.
        VertexAttribute[] billboardAttributes =
        [
            new VertexAttribute(VertexFormat.Float32x4, 0, 0),
            new VertexAttribute(VertexFormat.Float32x4, 16, 1),
            new VertexAttribute(VertexFormat.Float32x4, 32, 2),
            new VertexAttribute(VertexFormat.Float32x4, 48, 3),
            new VertexAttribute(VertexFormat.Float32x4, 64, 4),
            new VertexAttribute(VertexFormat.Float32x4, 80, 5),
            new VertexAttribute(VertexFormat.Float32x4, 96, 6),
        ];

        VertexBufferLayout layout = new VertexBufferLayout
        {
            Stride = (uint)Unsafe.SizeOf<ParticleBillboardInstance>(),
            StepMode = VertexStepMode.Instance,
            Attributes = billboardAttributes,
        };

        VertexBufferLayout[] buffers = [layout];
        RenderPipelineHandle pso = CreatePipeline(m_pipelineLayout, vs, ps, buffers, colorFormat,
            mode);
        if (!pso.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        entry.Pso = pso;
        entry.ShaderVersion = shaderVersion;
        return pso;
    }

    /// The pipeline slot for a blend mode drawing into a colour format, encoded or not, made empty
    /// the first time.
    /// One per format, not one rebuilt when the format changes: an effect drawn before tonemap
    /// (the HDR colour) and one after it (the target's) in the same frame each keep theirs, and a
    /// pipeline an earlier pass recorded is never destroyed under it.
    private static ref ParticlePipelineEntry PipelineSlot(List<ParticlePipelineEntry> slots,
        TextureFormat colorFormat, ParticleBlendMode mode, bool encoded)
    {
        Span<ParticlePipelineEntry> span = CollectionsMarshal.AsSpan(slots);
        for (int i = 0; i < span.Length; i++)
        {
            if ((span[i].Format == colorFormat) && (span[i].Mode == mode)
                && (span[i].Encoded == encoded))
            {
                return ref span[i];
            }
        }

        slots.Add(new ParticlePipelineEntry { Format = colorFormat, Mode = mode, Encoded = encoded });
        return ref CollectionsMarshal.AsSpan(slots)[^1];
    }

    private void DestroyPipelines(List<ParticlePipelineEntry> slots)
    {
        Span<ParticlePipelineEntry> span = CollectionsMarshal.AsSpan(slots);
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].Pso.IsValid)
            {
                m_device.DestroyRenderPipeline(ref span[i].Pso);
            }
        }

        slots.Clear();
    }

    private RenderPipelineHandle EnsureTrailPipeline(TextureFormat colorFormat,
        ParticleBlendMode mode, bool encoded)
    {
        ref ParticlePipelineEntry entry = ref PipelineSlot(m_trail, colorFormat, mode, encoded);
        string vertexShader = VertexShaderFor("particletrail", mode);
        string pixelShader = PixelShaderFor("particletrail", mode);
        ulong shaderVersion = m_shaders.Version(vertexShader) + m_shaders.Version(pixelShader);
        if (entry.Pso.IsValid && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pso;
        }

        if (entry.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pso);
        }

        ShaderModuleHandle vs = m_shaders.GetVariant(vertexShader,
            Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle ps = m_shaders.GetVariant(pixelShader,
            Diligent.Shaders.ShaderStage.Fragment,
            encoded ? ShaderFlags.EncodedOutput : ShaderFlags.None);
        if (!vs.IsValid || !ps.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] trailAttributes =
        [
            new VertexAttribute(VertexFormat.Float32x3, 0, 0),
            new VertexAttribute(VertexFormat.Float32x2, 12, 1),
            new VertexAttribute(VertexFormat.Float32x4, 20, 2),
        ];

        VertexBufferLayout layout = new VertexBufferLayout
        {
            Stride = (uint)Unsafe.SizeOf<TrailVertex>(),
            StepMode = VertexStepMode.Vertex,
            Attributes = trailAttributes,
        };

        VertexAttribute[] distortionAttributes =
            [new VertexAttribute(VertexFormat.Float32x4, 0, 3)];
        VertexBufferLayout[] buffers = (mode == ParticleBlendMode.Distortion)
            ?
            [
                layout,
                new VertexBufferLayout
                {
                    Stride = (uint)Unsafe.SizeOf<TrailDistortion>(),
                    StepMode = VertexStepMode.Instance,
                    Attributes = distortionAttributes,
                },
            ]
            : [layout];
        RenderPipelineHandle pso = CreatePipeline(m_trailPipelineLayout, vs, ps, buffers,
            colorFormat, mode);
        if (!pso.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        entry.Pso = pso;
        entry.ShaderVersion = shaderVersion;
        return pso;
    }

    /// What both pipelines share: blended, depth tested against the scene but never writing to
    /// it, and never culled.
    private RenderPipelineHandle CreatePipeline(PipelineLayoutHandle pipelineLayout,
        ShaderModuleHandle vs, ShaderModuleHandle ps, VertexBufferLayout[] buffers,
        TextureFormat colorFormat, ParticleBlendMode mode)
    {
        ColorTargetState target = new ColorTargetState
        {
            Format = colorFormat,
            Blend = BlendFor(mode),
        };

        ColorTargetState[] targets = [target];
        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(ps, Diligent.RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = new DepthStencilState
            {
                Format = m_depthFormat,
                DepthTestEnabled = true,
                DepthWriteEnabled = false,
                DepthCompare = Depth.NearerOrEqual,
            },
            Label = BlendLabel(mode),
        };

        desc.Vertex.Shader = new ProgrammableStage(vs, Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        return m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pso)
            ? pso
            : RenderPipelineHandle.Invalid;
    }

    /// Six indices, so the shader generated quad draws through an indexed draw.
    private unsafe Result CreateQuadIndices()
    {
        ReadOnlySpan<ushort> indices = [0, 1, 2, 3, 4, 5];

        BufferDesc desc = new BufferDesc
        {
            Size = sizeof(ushort) * 6,
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "particle.indices",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out m_indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        void* mapped = m_device.Map(m_indexBuffer);
        if (mapped != null)
        {
            indices.CopyTo(new Span<ushort>(mapped, 6));
            m_device.Unmap(m_indexBuffer);
        }

        return Result.Ok;
    }

    /// An IDENTITY index buffer, which is what lets a ribbon's triangle list go through the
    /// indexed draw a resolved draw always is.
    private unsafe Result CreateTrailIndices()
    {
        BufferDesc desc = new BufferDesc
        {
            Size = (ulong)TrailMaxIndices * sizeof(uint),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "particle.trailindices",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out m_trailIndexBuffer))
        {
            return ErrorCode.Unknown;
        }

        void* mapped = m_device.Map(m_trailIndexBuffer);
        if (mapped != null)
        {
            Span<uint> indices = new Span<uint>(mapped, (int)TrailMaxIndices);
            for (uint k = 0; k < TrailMaxIndices; k++)
            {
                indices[(int)k] = k;
            }

            m_device.Unmap(m_trailIndexBuffer);
        }

        return Result.Ok;
    }

    /// The default texture: white with a squared falloff to the edge, generated once. A
    /// component can still supply its own atlas over it.
    private Result CreateSoftDot()
    {
        byte[] pixels = new byte[DotSize * DotSize * 4];
        for (uint y = 0; y < DotSize; y++)
        {
            for (uint x = 0; x < DotSize; x++)
            {
                float fx = ((x + 0.5f) / DotSize * 2.0f) - 1.0f;
                float fy = ((y + 0.5f) / DotSize * 2.0f) - 1.0f;

                // Nought at the centre through one at the edge.
                float distance = Sqrt((fx * fx) + (fy * fy));
                float alpha = 1.0f - distance;
                alpha = (alpha < 0.0f) ? 0.0f : alpha * alpha;

                int i = (int)((y * DotSize) + x) * 4;
                pixels[i + 0] = 255;
                pixels[i + 1] = 255;
                pixels[i + 2] = 255;
                pixels[i + 3] = (byte)(alpha * 255.0f);
            }
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = DotSize,
            Height = DotSize,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "particle.softdot",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out m_whiteTexture))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!m_device.CreateTextureView(m_whiteTexture, viewDesc).TryGetValue(out m_whiteView))
        {
            return ErrorCode.Unknown;
        }

        IQueue? queue = m_device.GetQueue(QueueType.Graphics);
        if (queue == null)
        {
            return Result.Ok;
        }

        if (queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = DotSize * 4,
                RowsPerImage = DotSize,
            };

            batch.WriteTexture(m_whiteTexture, pixels, layout,
                new Extent3D(DotSize, DotSize, 1));
            _ = batch.Submit();
            queue.DestroyTransferBatch(ref batch);
        }

        return Result.Ok;
    }

    private void Shutdown()
    {
        foreach (KeyValuePair<TextureViewHandle, BindGroupHandle> pair in m_texBindGroups)
        {
            BindGroupHandle bindGroup = pair.Value;
            if (bindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref bindGroup);
            }
        }

        m_texBindGroups.Clear();

        for (int i = 0; i < m_depthGroups.Count; i++)
        {
            BindGroupHandle group = m_depthGroups[i];
            m_device.DestroyBindGroup(ref group);
        }

        m_depthGroups.Clear();

        if (m_viewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_viewBindGroup);
        }

        DestroyPipelines(m_billboard);
        DestroyPipelines(m_trail);

        if (m_trailIndexBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_trailIndexBuffer);
        }

        if (m_indexBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_indexBuffer);
        }

        if (m_trailPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_trailPipelineLayout);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_whiteView.IsValid)
        {
            m_device.DestroyTextureView(ref m_whiteView);
        }

        if (m_whiteTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_whiteTexture);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_depthLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_depthLayout);
        }

        if (m_texLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_texLayout);
        }

        if (m_viewLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_viewLayout);
        }
    }
}
