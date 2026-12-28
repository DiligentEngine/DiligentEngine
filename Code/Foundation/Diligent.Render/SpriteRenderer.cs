using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// Draws textured billboard quads.
///
/// The quad's six vertices are generated in the vertex shader from the vertex index and
/// hardware instanced, the per sprite data arriving as instance stepped vertex attributes.
/// Sprites register for the TRANSPARENT category and so interleave with transparent meshes by
/// depth, sharing the blended forward pass: alpha or additive blending, depth tested against
/// the scene but never written, and no culling.
///
/// Consecutive sprites that share a texture and a blend mode fuse into one instanced draw.
/// A resolved draw is always indexed, so a static six index buffer drives the generated quad.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class SpriteRenderer : Renderer, IDisposable
{
    /// The view ring's start; it grows to the views a frame has.
    private const uint MinViews = 8;

    /// Two matrices, padded up to the dynamic uniform alignment.
    private const ulong ViewSlotSize = 256;

    private static readonly ushort[] Categories =
        [RenderCategories.Transparent, RenderCategories.Distortion];

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly DynamicUniformRing m_instanceRing;
    private readonly ViewUniformRing m_viewRing;
    private readonly List<SpritePipelineEntry> m_pipelines = [];

    /// Keyed by the view's handle and the sampler's, which never name others once their own are
    /// destroyed. A texture destroys its view and its sampler together, so a destroyed view's
    /// group goes when the next group is made (DropGroupsOfDestroyedViews).
    private readonly Dictionary<(TextureViewHandle View, SamplerHandle Sampler), BindGroupHandle>
        m_texBindGroups = [];

    private BindGroupLayoutHandle m_viewLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_texLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;

    /// What a ring or a swirl with no picture of its own samples: white, so its alpha masks
    /// nothing.
    private TextureHandle m_whiteTexture = TextureHandle.Invalid;
    private TextureViewHandle m_whiteView = TextureViewHandle.Invalid;

    private BindGroupHandle m_viewBindGroup = BindGroupHandle.Invalid;
    private uint m_viewBindGroupGeneration = 0xFFFFFFFF;
    private TextureFormat m_depthFormat = TextureFormat.Depth32Float;

    public SpriteRenderer(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_instanceRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<SpriteInstance>(), BufferUsage.Vertex | BufferUsage.CopyDst,
            "sprite.instances");
        m_viewRing = new ViewUniformRing(device, framesInFlight, ViewSlotSize, MinViews,
            "sprite.view");
    }

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    /// View slots the ring holds per frame, and those this frame took.
    public uint ViewSlotsPerFrame => m_viewRing.SlotsPerFrame;

    public uint ViewSlotsUsed => m_viewRing.FrameSlots;

    public unsafe Result Initialize()
    {
        // Group nought is the view's constants, at a dynamic offset; group one the sprite's
        // texture and its sampler.
        BindGroupLayoutEntry viewEntry = BindGroupLayoutEntry.UniformBuffer(0,
            RHI.ShaderStage.Vertex);
        viewEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry[] viewEntries = [viewEntry];
        BindGroupLayoutDesc viewLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = viewEntries,
        };

        if (!m_device.CreateBindGroupLayout(viewLayoutDesc).TryGetValue(out m_viewLayout))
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

        BindGroupLayoutHandle[] layouts = [m_viewLayout, m_texLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out m_pipelineLayout))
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

        // A static six index buffer, so the generated quad draws through an indexed draw.
        ReadOnlySpan<ushort> indices = [0, 1, 2, 3, 4, 5];
        BufferDesc bufferDesc = new BufferDesc
        {
            Size = sizeof(ushort) * 6,
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "sprite.indices",
        };

        if (!m_device.CreateBuffer(bufferDesc).TryGetValue(out m_indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        void* mapped = m_device.Map(m_indexBuffer);
        if (mapped != null)
        {
            indices.CopyTo(new Span<ushort>(mapped, 6));
            m_device.Unmap(m_indexBuffer);
        }

        return CreateWhiteTexture() ? Result.Ok : ErrorCode.Unknown;
    }

    public override void PrepareFrame(uint maxDraws, uint frameIndex)
    {
        // One draw pass, the blended forward, so the instance ring only needs the draw count
        // itself: there are no cascades or prepasses re emitting the same sprites. The view
        // ring holds a slot per view, grown to the views a frame has.
        _ = m_instanceRing.Reserve((maxDraws == 0) ? 1 : maxDraws);
        m_instanceRing.BeginFrame(frameIndex);
        _ = m_viewRing.BeginFrame(frameIndex);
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

        // Once a frame per view, however many runs it resolves: a slot per run spent the ring
        // within a view, and its later runs drew nothing.
        GpuSpriteView viewUniforms = new GpuSpriteView
        {
            ViewProj = context.ViewProj,
            View = context.ViewMatrix,
        };

        if (!m_viewRing.SlotFor(&viewUniforms, (uint)Unsafe.SizeOf<GpuSpriteView>(),
            out uint viewOffset))
        {
            return;
        }

        // Fuse consecutive sprites sharing a texture, a sampler and a blend mode into one
        // instanced draw. A distorting sprite draws into the view's offset image and nothing
        // else, so it never shares a run with a coloured one.
        int i = 0;
        while (i < items.Length)
        {
            SpriteRenderData head = (SpriteRenderData)items[i].Data!;

            int j = i + 1;
            while (j < items.Length)
            {
                SpriteRenderData next = (SpriteRenderData)items[j].Data!;
                if ((next.Texture != head.Texture) || (next.Sampler != head.Sampler)
                    || (next.Additive != head.Additive) || (next.Category != head.Category))
                {
                    break;
                }

                j++;
            }

            uint count = (uint)(j - i);
            DynamicUniformRange instanceRange = m_instanceRing.AllocateRange(count);
            if (instanceRange.Ok)
            {
                Span<SpriteInstance> instances =
                    new Span<SpriteInstance>(instanceRange.Ptr, (int)count);
                for (int k = i; k < j; k++)
                {
                    SpriteRenderData sprite = (SpriteRenderData)items[k].Data!;
                    instances[k - i] = new SpriteInstance
                    {
                        Position = sprite.WorldCenter,
                        Width = sprite.Size.X,
                        Height = sprite.Size.Y,
                        Orientation = sprite.Orientation,
                        Offset = sprite.Offset,
                        UvRotated = sprite.UvRotated ? 1.0f : 0.0f,
                        Roll = sprite.Roll,
                        DistortionShape = (float)sprite.Distortion.Shape,
                        DistortionStrength = sprite.Distortion.Strength,
                        DistortionScroll = ScrolledBy(sprite.Distortion.Scroll,
                            context.TimeSeconds),
                        DistortionRadius = sprite.Distortion.Radius,
                        DistortionWidth = sprite.Distortion.Width,
                        Tint = new Float4(sprite.Tint.R, sprite.Tint.G, sprite.Tint.B,
                            sprite.Tint.A),
                        UvRect = sprite.UvRect,
                        AxisRight = sprite.AxisRight,
                        AxisUp = sprite.AxisUp,
                    };
                }

                bool distorts = head.Category == RenderCategories.Distortion;
                RenderPipelineHandle pipeline = EnsurePipeline(context.ColorFormat,
                    head.Additive, distorts);
                TextureViewHandle texture = head.Texture.IsValid ? head.Texture : m_whiteView;
                BindGroupHandle texBindGroup = EnsureTextureBindGroup(texture, head.Sampler);
                if (pipeline.IsValid && texBindGroup.IsValid)
                {
                    outDraws.Add(new ResolvedDraw
                    {
                        Pso = pipeline,
                        ViewSet = viewBindGroup,
                        ViewDynamic = true,
                        ViewOffset = viewOffset,
                        DrawSet = texBindGroup,
                        VertexBuffer0 = m_instanceRing.Buffer,
                        VertexOffset0 = instanceRange.ByteOffset,
                        IndexBuffer = m_indexBuffer,
                        IndexFormat = IndexFormat.UInt16,
                        IndexCount = 6,
                        InstanceCount = count,
                    });
                }
            }

            i = j;
        }
    }

    public override void FinishFrame()
    {
        m_instanceRing.EndFrame();
        m_viewRing.EndFrame();
    }

    public void Dispose()
    {
        Shutdown();
        m_instanceRing.Dispose();
        m_viewRing.Dispose();
    }

    /// One group over the whole view ring, the view chosen by a dynamic offset. Rebuilt when
    /// the ring grows; the old one is destroyed, the device keeping it while a frame in flight
    /// uses it.
    private BindGroupHandle EnsureViewBindGroup()
    {
        uint generation = m_viewRing.Generation;
        if (m_viewBindGroup.IsValid && (m_viewBindGroupGeneration == generation))
        {
            return m_viewBindGroup;
        }

        if (m_viewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_viewBindGroup);
        }

        if (!m_viewRing.Buffer.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] entries =
            [BindGroupEntry.BufferEntry(m_viewRing.Buffer, 0, ViewSlotSize)];
        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_viewLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return BindGroupHandle.Invalid;
        }

        m_viewBindGroup = bindGroup;
        m_viewBindGroupGeneration = generation;
        return m_viewBindGroup;
    }

    private BindGroupHandle EnsureTextureBindGroup(TextureViewHandle texture, SamplerHandle sampler)
    {
        if (!texture.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_texBindGroups.TryGetValue((texture, sampler), out BindGroupHandle existing))
        {
            return existing;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(texture),
            BindGroupEntry.SamplerEntry(sampler.IsValid ? sampler : m_sampler),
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

        BindGroups.DropGroupsOfDestroyedViews(m_device, m_texBindGroups, static key => key.View);
        m_texBindGroups[(texture, sampler)] = bindGroup;
        return bindGroup;
    }

    /// How far an offset map scrolling at `scroll` texture coordinates a second has slid by
    /// `seconds`, kept within one repeat so the precision does not wear away as time grows.
    private static Float2 ScrolledBy(Float2 scroll, float seconds)
    {
        float x = scroll.X * seconds;
        float y = scroll.Y * seconds;
        return new Float2(x - MathF.Floor(x), y - MathF.Floor(y));
    }

    private RenderPipelineHandle EnsurePipeline(TextureFormat colorFormat, bool additive,
        bool distorts)
    {
        // A distorting sprite has its own pixel shader, which writes an offset rather than a
        // colour, and its own vertex stage, which hands that shader what it needs.
        string shaderName = distorts ? "sprite_distortion" : "sprite";
        ulong shaderVersion = m_shaders.Version(shaderName);

        Span<SpritePipelineEntry> cached = CollectionsMarshal.AsSpan(m_pipelines);
        int index = -1;
        for (int i = 0; i < cached.Length; i++)
        {
            if ((cached[i].Format == colorFormat) && (cached[i].Additive == additive)
                && (cached[i].Distorts == distorts))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            m_pipelines.Add(new SpritePipelineEntry
            {
                Format = colorFormat,
                Additive = additive,
                Distorts = distorts,
            });

            index = m_pipelines.Count - 1;
            cached = CollectionsMarshal.AsSpan(m_pipelines);
        }

        ref SpritePipelineEntry entry = ref cached[index];
        if (entry.Pipeline.IsValid && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pipeline;
        }

        if (entry.Pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pipeline);
            entry.Pipeline = RenderPipelineHandle.Invalid;
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant(shaderName, Shaders.ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant(shaderName,
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        // Nine float4s, each carrying SpriteInstance's named fields at its tested offsets.
        VertexAttribute[] attributes =
        [
            new VertexAttribute(VertexFormat.Float32x4, 0, 0),
            new VertexAttribute(VertexFormat.Float32x4, 16, 1),
            new VertexAttribute(VertexFormat.Float32x4, 32, 2),
            new VertexAttribute(VertexFormat.Float32x4, 48, 3),
            new VertexAttribute(VertexFormat.Float32x4, 64, 4),
            new VertexAttribute(VertexFormat.Float32x4, 80, 5),
            new VertexAttribute(VertexFormat.Float32x4, 96, 6),
            new VertexAttribute(VertexFormat.Float32x4, 112, 7),
            new VertexAttribute(VertexFormat.Float32x4, 128, 8),
        ];

        VertexBufferLayout[] bufferLayouts =
        [
            new VertexBufferLayout
            {
                Stride = (uint)Unsafe.SizeOf<SpriteInstance>(),
                StepMode = VertexStepMode.Instance,
                Attributes = attributes,
            },
        ];

        // An additive sprite blends ALPHA WEIGHTED, rather than through the plain accumulate:
        // a texel the texture left transparent then adds nothing, instead of dumping its
        // usually white colour into the scene. Only the opaque part glows.
        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
                // Distortion offsets ADD, so overlapping distortions sum in any order.
                Blend = distorts
                    ? BlendState.Additive
                    : additive
                    ? new BlendState(
                        new BlendComponent(BlendFactor.SrcAlpha, BlendFactor.One,
                            BlendOperation.Add),
                        new BlendComponent(BlendFactor.One, BlendFactor.One,
                            BlendOperation.Add))
                    : BlendState.AlphaBlend,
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
            DepthStencil = new DepthStencilState
            {
                Format = m_depthFormat,
                DepthTestEnabled = true,
                DepthWriteEnabled = false,
                DepthCompare = Depth.NearerOrEqual,
            },
            Label = distorts ? "sprite.distortion" : additive ? "sprite.additive" : "sprite.alpha",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = bufferLayouts;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        // Through the span again: the list may have grown since, and the entry is a struct.
        ref SpritePipelineEntry built = ref CollectionsMarshal.AsSpan(m_pipelines)[index];
        built.Pipeline = pipeline;
        built.ShaderVersion = shaderVersion;
        return pipeline;
    }

    private bool CreateWhiteTexture()
    {
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 1,
            Height = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "sprite.white",
        };

        if (!m_device.CreateTexture(desc).TryGetValue(out m_whiteTexture))
        {
            return false;
        }

        IQueue queue = m_device.GetQueue(QueueType.Graphics, 0);
        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch) || (batch == null))
        {
            return false;
        }

        byte[] pixel = [255, 255, 255, 255];
        batch.WriteTexture(m_whiteTexture, pixel, new TextureDataLayout
        {
            BytesPerRow = 4,
            RowsPerImage = 1,
        }, new Extent3D(1, 1, 1));
        bool submitted = !batch.Submit().IsError;
        queue.DestroyTransferBatch(ref batch);

        return submitted && m_device.CreateTextureView(m_whiteTexture, new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        }).TryGetValue(out m_whiteView);
    }

    private void Shutdown()
    {
        // Through a copy of each handle, where the Beef destroyed through the iterator's ref:
        // the dictionary is cleared straight after, so nothing reads the stale handle.
        foreach (BindGroupHandle value in m_texBindGroups.Values)
        {
            BindGroupHandle group = value;
            if (group.IsValid)
            {
                m_device.DestroyBindGroup(ref group);
            }
        }

        m_texBindGroups.Clear();

        if (m_viewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_viewBindGroup);
        }

        Span<SpritePipelineEntry> entries = CollectionsMarshal.AsSpan(m_pipelines);
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i].Pipeline.IsValid)
            {
                m_device.DestroyRenderPipeline(ref entries[i].Pipeline);
            }
        }

        m_pipelines.Clear();

        if (m_indexBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_indexBuffer);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_whiteView.IsValid)
        {
            m_device.DestroyTextureView(ref m_whiteView);
        }

        if (m_whiteTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_whiteTexture);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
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
