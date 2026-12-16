using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.Textures;
using static Diligent.Core.Math;

namespace Diligent.VG.Renderer;

/// Draws a batch through the RHI.
///
/// It does NOT own the device or the swap chain. It owns its pipelines, its per frame buffers, and
/// a cache of the GPU textures it uploaded.
public sealed class VGRenderer : IDisposable
{
    /// Pad, repeat and mirror: one bind group slot each, because the spread picks the sampler and
    /// the sampler is part of the bind group.
    private const int SpreadCount = 3;

    /// The stencil bit planes, which must match what the fill phases assume: the top bit is the
    /// clip mask and the low seven accumulate fill winding.
    private const byte ClipBit = 0x80;
    private const byte WindingMask = 0x7F;

    /// The INITIAL per frame vertex capacity. It grows on demand.
    private const int InitialVertexCapacity = 131072;

    /// The ceiling growth stops at. Past this a draw list is refused rather than consuming
    /// unbounded memory.
    private const int MaxVertexCapacity = 131072 * 16;

    /// One slot per SLICE, which in practice means one per surface, and one per layer.
    private const int MaxUniformSlots = 256;

    /// Layer targets come in sizes rounded up to a bucket, so a layer that changes size a little
    /// (an animated panel) keeps its target; the composite samples just the content's part.
    private const uint LayerTargetBucket = 64;

    /// The BeginFrames of a frame slot a layer target may go unused before it is freed.
    private const int LayerTargetIdleFrames = 120;

    /// The dynamic offset alignment, which is larger than the uniforms themselves.
    private const int UniformSlotSize = 256;

    /// The INITIAL capacity of a frame's unified records (UnifiedBatch.Records), about two
    /// thousand boxes. It grows on demand.
    private const uint InitialRecordCapacity = 16384;

    /// One record's bytes: four floats.
    private const uint RecordSize = 16;

    /// The Prepares a rebuilt batch or a set of textures may go unused before it is let go.
    private const ulong UnifiedIdlePrepares = 240;

    private const int BlendVariantCount = 3;
    private const int ClippedBlendCount = 4;

    /// Indexed by blend mode minus one, then by kind: the Normal variants are the eagerly built
    /// pipelines below. A rectangular array, where Beef declared a fixed sized array of fixed
    /// sized arrays.
    private readonly RenderPipelineHandle[,] m_blendPipelines =
        new RenderPipelineHandle[BlendVariantCount, PipelineKinds.Count];

    /// Indexed by blend mode, then by kind. Normal IS a variant here, because clipping changes the
    /// stencil state whatever the blend is.
    private readonly RenderPipelineHandle[,] m_clippedPipelines =
        new RenderPipelineHandle[ClippedBlendCount, PipelineKinds.Count];

    private readonly List<BufferHandle> m_vertexBuffers = [];
    private readonly List<BufferHandle> m_indexBuffers = [];
    private readonly List<BufferHandle> m_uniformBuffers = [];

    private readonly List<int> m_frameVertexCapacity = [];

    /// By the image it uploads, by REFERENCE: an identity, never dereferenced. Looked up for every
    /// texture a frame's draws switch to, so a map, not a list, as an editor draws thousands of
    /// thumbnails.
    private readonly Dictionary<ImageData, CachedTexture> m_textureCache =
        new Dictionary<ImageData, CachedTexture>(ReferenceEqualityComparer.Instance);

    private readonly List<ImageData> m_batchTextures = [];
    private readonly List<VGCommand> m_drawCommands = [];

    /// This frame's slices' layers (VGRenderSlice.LayerStart).
    private readonly List<PreparedLayer> m_layers = [];

    /// Every frame slot's layer targets, each tagged with its slot.
    private readonly List<LayerTarget> m_layerTargets = [];

    private readonly List<uint> m_frameVertexOffsets = [];
    private readonly List<uint> m_frameIndexOffsets = [];
    private readonly List<uint> m_frameUniformSlotCount = [];

    /// What each frame slot's buffers hold, slice by slice in the order Prepare was called. It
    /// outlives the frame: a slot's buffers keep their bytes until something is written over them.
    private readonly List<List<UploadedGeometry>> m_frameUploads = [];

    /// How many slices the frame has prepared in its slot, which is the next one's place in
    /// m_frameUploads.
    private readonly List<int> m_frameSliceCount = [];

    /// Beside m_drawCommands, one for one: which of them the unified pipeline draws, and with what
    /// textures.
    private readonly List<UnifiedDraw> m_unifiedDraws = [];

    /// The batches rebuilt for the unified pipeline, one for each drawn lately.
    private readonly List<UnifiedBatch> m_unifiedBatches = [];

    /// Per frame slot: what the keys of its vertices point to.
    private readonly List<BufferHandle> m_recordBuffers = [];
    private readonly List<uint> m_frameRecordCapacity = [];
    private readonly List<uint> m_frameRecordOffsets = [];
    private uint m_targetRecordCapacity = InitialRecordCapacity;

    private readonly Dictionary<UnifiedGroupKey, UnifiedGroup> m_unifiedGroups = [];

    /// How many batches were prepared for the unified pipeline, which is what its idle times count.
    private ulong m_unifiedPrepares;

    /// The layers by depth, kept to reuse its storage: Prepare and RenderLayers each fill it.
    private readonly List<int> m_layerOrder = [];

    private IDevice? m_device;
    private IQueue? m_queue;
    private int m_frameCount;
    private TextureFormat m_targetFormat = TextureFormat.BGRA8UnormSrgb;
    private VGTargetConfig m_targetConfig = new VGTargetConfig();
    private bool m_initialized;
    private VGRenderStats m_lastRenderStats = new VGRenderStats();
    private VGRenderStats m_lastLayerStats = new VGRenderStats();

    // Borrowed: the shader system owns these and outlives the renderer. Kept so a blend variant
    // can be built lazily on first use.
    private ShaderModuleHandle m_vertexModule;
    private ShaderModuleHandle m_fragmentModule;
    private ShaderModuleHandle m_distanceFieldModule;
    private ShaderModuleHandle m_gradRadialModule;
    private ShaderModuleHandle m_gradConicModule;
    private ShaderModuleHandle m_boxShadowModule;

    /// Analytic boxes (VGDrawMode.Box): a vertex shader of their own as well.
    private ShaderModuleHandle m_boxVertexModule;
    private ShaderModuleHandle m_boxFragmentModule;

    /// Layer composites (VGDrawMode.Layer).
    private ShaderModuleHandle m_layerFragmentModule;

    /// The unified pipeline (vg_unified), optional: without it every command has its own pipeline.
    private ShaderModuleHandle m_unifiedVertexModule;
    private ShaderModuleHandle m_unifiedFragmentModule;

    private BindGroupLayoutHandle m_unifiedBindGroupLayout;
    private PipelineLayoutHandle m_unifiedPipelineLayout;
    private RenderPipelineHandle m_unifiedPipeline;

    private BindGroupLayoutHandle m_bindGroupLayout;
    private PipelineLayoutHandle m_pipelineLayout;

    private RenderPipelineHandle m_pipeline;
    private RenderPipelineHandle m_distanceFieldPipeline;
    private RenderPipelineHandle m_gradRadialPipeline;
    private RenderPipelineHandle m_gradConicPipeline;

    /// Invalid when absent: a host that never supplies the shadow shader draws no box shadows at
    /// all, rather than drawing the quadrant quads as flat colour.
    private RenderPipelineHandle m_boxShadowPipeline;

    /// Likewise: box vertices are not VG vertices, so no other pipeline can draw them.
    private RenderPipelineHandle m_boxPipeline;

    /// Likewise: a layer target holds premultiplied colour, which the default shader would
    /// multiply again.
    private RenderPipelineHandle m_layerPipeline;

    /// The layer blur (vg_blur): without it a blurred layer composites sharp.
    private RenderPipelineHandle m_blurPipeline;

    private RenderPipelineHandle m_stencilWriteNonZero;
    private RenderPipelineHandle m_stencilWriteEvenOdd;
    private RenderPipelineHandle m_coverPipeline;
    private RenderPipelineHandle m_coverGradRadialPipeline;
    private RenderPipelineHandle m_coverGradConicPipeline;
    private RenderPipelineHandle m_clippedWriteNonZero;
    private RenderPipelineHandle m_clippedWriteEvenOdd;
    private RenderPipelineHandle m_clipApplyPipeline;
    private RenderPipelineHandle m_clipClearPipeline;

    /// Clamp, for images and padded gradients alike. Repeat would bleed the opposite edge into the
    /// bilinear taps at zero and one.
    private SamplerHandle m_sampler;
    private SamplerHandle m_samplerRepeat;
    private SamplerHandle m_samplerMirror;

    /// Only ever grows. An overflowing Prepare raises it and skips that slice; the buffers are
    /// resized at the next BeginFrame, when the slot's previous submission is done.
    private int m_targetVertexCapacity = InitialVertexCapacity;
    private bool m_capacityWarned;

    /// Once, when a frame's uniform slots run out.
    private bool m_uniformSlotsWarned;

    public bool IsInitialized => m_initialized;

    /// Whether Initialize was given a stencil capable target. A host gates the context's stencil
    /// fills on this.
    public bool StencilFillsSupported => m_coverPipeline.IsValid;

    public int CachedTextureCount => m_textureCache.Count;

    /// How many Prepares uploaded geometry. One that found its batch already in the slot's buffers
    /// is not counted, which is what lets a test prove the skip fires.
    public ulong GeometryUploadCount { get; private set; }

    /// What the LAST Render did with its commands. Observable headlessly, so the dispatch
    /// decisions can be checked on the null backend without a pixel probe.
    public VGRenderStats LastRenderStats => m_lastRenderStats;

    /// What the last RenderLayers did: the layers it drew and their commands.
    public VGRenderStats LastLayerStats => m_lastLayerStats;

    /// The stencil capable format a device actually accepts at this sample count, probed with a
    /// tiny texture.
    ///
    /// Probed rather than assumed, because drivers commonly support only ONE of the two combined
    /// formats. Undefined means none, and the host then skips the stencil config.
    public static TextureFormat PickStencilCapableFormat(IDevice device, uint sampleCount)
    {
        foreach (TextureFormat format in (ReadOnlySpan<TextureFormat>)
        [
            TextureFormat.Depth24PlusStencil8,
            TextureFormat.Depth32FloatStencil8,
            TextureFormat.Stencil8,
        ])
        {
            TextureDesc desc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = format,
                Width = 4,
                Height = 4,
                Depth = 1,
                Usage = TextureUsage.DepthStencil,
                SampleCount = sampleCount,
            };

            if (device.CreateTexture(desc).TryGetValue(out TextureHandle probe))
            {
                device.DestroyTexture(ref probe);
                return format;
            }
        }

        return TextureFormat.Undefined;
    }

    /// Maps a command's content space clip into framebuffer coordinates.
    ///
    /// Clamped to the content box FIRST and offset second, so a viewport sub rectangle's content
    /// can never bleed into a neighbouring view. Pure, so it is testable without a device.
    public static ScissorRect ComputeScissor(Rectangle clipRect, int viewportX, int viewportY,
        uint width, uint height)
    {
        // Ceil on the near edge and floor on the far one, so a partially covered pixel is EXCLUDED
        // rather than included: a scissor that grew by rounding would let content spill a pixel
        // past its clip.
        int startX = (int)Ceil(Max(0.0f, clipRect.X));
        int startY = (int)Ceil(Max(0.0f, clipRect.Y));
        int endX = (int)Floor(Min(clipRect.X + clipRect.Width, width));
        int endY = (int)Floor(Min(clipRect.Y + clipRect.Height, height));

        ScissorRect rect = new ScissorRect
        {
            X = viewportX + startX,
            Y = viewportY + startY,
            Width = (uint)int.Max(0, endX - startX),
            Height = (uint)int.Max(0, endY - startY),
        };

        return rect;
    }

    /// Brings the renderer up against a device and the already compiled shader modules.
    ///
    /// The optional modules each unlock a pipeline family. Passing none of them leaves a renderer
    /// that draws ordinary geometry and silently SKIPS the commands it has no pipeline for, which
    /// is what keeps a stale batch from drawing winding fans as colour.
    public Result Initialize(IDevice device, ShaderModuleHandle vertexShader,
        ShaderModuleHandle fragmentShader, TextureFormat targetFormat, int frameCount,
        ShaderModuleHandle distanceFieldFragmentShader = default,
        ShaderModuleHandle gradRadialFragmentShader = default,
        ShaderModuleHandle gradConicFragmentShader = default,
        VGTargetConfig? targetConfig = null,
        ShaderModuleHandle boxShadowFragmentShader = default,
        ShaderModuleHandle boxVertexShader = default,
        ShaderModuleHandle boxFragmentShader = default,
        ShaderModuleHandle layerFragmentShader = default,
        ShaderModuleHandle blurVertexShader = default,
        ShaderModuleHandle blurFragmentShader = default,
        ShaderModuleHandle unifiedVertexShader = default,
        ShaderModuleHandle unifiedFragmentShader = default)
    {
        // Nullable, because a C# default parameter must be a constant and `new VGTargetConfig()`
        // is not one: its field initialisers run. Null means the plain pass, which is what
        // VGTargetConfig's own defaults say.
        VGTargetConfig config = targetConfig ?? new VGTargetConfig();

        m_device = device;
        m_queue = device.GetQueue(QueueType.Graphics, 0);
        m_targetFormat = targetFormat;
        m_frameCount = frameCount;
        m_targetConfig = config;

        m_vertexModule = vertexShader;
        m_fragmentModule = fragmentShader;
        m_distanceFieldModule = distanceFieldFragmentShader;
        m_gradRadialModule = gradRadialFragmentShader;
        m_gradConicModule = gradConicFragmentShader;
        m_boxShadowModule = boxShadowFragmentShader;
        m_boxVertexModule = boxVertexShader;
        m_boxFragmentModule = boxFragmentShader;
        m_layerFragmentModule = layerFragmentShader;
        m_unifiedVertexModule = unifiedVertexShader;
        m_unifiedFragmentModule = unifiedFragmentShader;

        if (CreateSamplers().IsError)
        {
            return ErrorCode.Unknown;
        }

        if (CreateLayouts().IsError)
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.None)
            .TryGetValue(out m_pipeline))
        {
            return ErrorCode.Unknown;
        }

        if (distanceFieldFragmentShader.IsValid
            && !CreatePipeline(vertexShader, distanceFieldFragmentShader, StencilRole.None)
                .TryGetValue(out m_distanceFieldPipeline))
        {
            return ErrorCode.Unknown;
        }

        if (gradRadialFragmentShader.IsValid
            && !CreatePipeline(vertexShader, gradRadialFragmentShader, StencilRole.None)
                .TryGetValue(out m_gradRadialPipeline))
        {
            return ErrorCode.Unknown;
        }

        if (gradConicFragmentShader.IsValid
            && !CreatePipeline(vertexShader, gradConicFragmentShader, StencilRole.None)
                .TryGetValue(out m_gradConicPipeline))
        {
            return ErrorCode.Unknown;
        }

        // The box shadow family, for the UI's blurred rounded rects. Direct fills only.
        if (boxShadowFragmentShader.IsValid
            && !CreatePipeline(vertexShader, boxShadowFragmentShader, StencilRole.None)
                .TryGetValue(out m_boxShadowPipeline))
        {
            return ErrorCode.Unknown;
        }

        // The analytic box family (VGContext.DrawBox): its own vertex layout and shaders.
        if (boxVertexShader.IsValid && boxFragmentShader.IsValid
            && !CreatePipeline(boxVertexShader, boxFragmentShader, StencilRole.None,
                layout: VertexLayoutKind.Box).TryGetValue(out m_boxPipeline))
        {
            return ErrorCode.Unknown;
        }

        // The layer composite (VGContext.PushLayer): samples a premultiplied target.
        if (layerFragmentShader.IsValid
            && !CreatePipeline(vertexShader, layerFragmentShader, StencilRole.None)
                .TryGetValue(out m_layerPipeline))
        {
            return ErrorCode.Unknown;
        }

        // The layer blur (a layer's Blur): one axis of a Gaussian over its target.
        if (blurVertexShader.IsValid && blurFragmentShader.IsValid
            && !CreateBlurPipeline(blurVertexShader, blurFragmentShader)
                .TryGetValue(out m_blurPipeline))
        {
            return ErrorCode.Unknown;
        }

        // The unified pipeline, over a layout of its own.
        if (unifiedVertexShader.IsValid && unifiedFragmentShader.IsValid
            && (CreateUnifiedLayout().IsError
                || !CreatePipeline(unifiedVertexShader, unifiedFragmentShader, StencilRole.None,
                    layout: VertexLayoutKind.Unified).TryGetValue(out m_unifiedPipeline)))
        {
            return ErrorCode.Unknown;
        }

        // The stencil families exist only with a host provided attachment.
        if ((config.DepthStencilFormat != TextureFormat.Undefined)
            && CreateStencilPipelines(vertexShader, fragmentShader, gradRadialFragmentShader,
                gradConicFragmentShader).IsError)
        {
            return ErrorCode.Unknown;
        }

        if (CreatePerFrameResources().IsError)
        {
            return ErrorCode.Unknown;
        }

        Resize(m_frameVertexOffsets, frameCount);
        Resize(m_frameIndexOffsets, frameCount);
        Resize(m_frameUniformSlotCount, frameCount);
        Resize(m_frameSliceCount, frameCount);
        Resize(m_frameRecordOffsets, frameCount);
        m_frameUploads.Clear();
        for (int i = 0; i < frameCount; i++)
        {
            m_frameUploads.Add([]);
        }

        m_initialized = true;
        return Result.Ok;
    }

    // === per frame ===

    /// Resets a frame slot's ring offsets. Called once before that frame's first Prepare.
    public void BeginFrame(int frameIndex)
    {
        m_frameVertexOffsets[frameIndex] = 0;
        m_frameIndexOffsets[frameIndex] = 0;
        m_frameUniformSlotCount[frameIndex] = 0;
        m_frameSliceCount[frameIndex] = 0;
        m_frameRecordOffsets[frameIndex] = 0;

        // Any pending growth applies NOW, while this slot is free for reuse.
        GrowFrameBuffers(frameIndex);
        GrowFrameRecords(frameIndex);
        ReleaseIdleUnified();

        m_drawCommands.Clear();
        m_unifiedDraws.Clear();
        m_batchTextures.Clear();
        m_layers.Clear();
        ReleaseLayerTargets(frameIndex);
    }

    /// Uploads one batch into the shared frame buffers, returning where it landed. A batch whose
    /// geometry the slot already holds there, from the last frame that used it, is not uploaded
    /// again.
    public VGRenderSlice Prepare(VGBatch batch, int frameIndex, uint width, uint height)
    {
        // The eviction list is the cache's invalidation signal, and it is processed even when the
        // batch draws nothing and BEFORE any upload.
        foreach (ImageData evicted in batch.EvictedTextures)
        {
            EvictCachedTexture(evicted);
        }

        if (batch.IsEmpty)
        {
            return new VGRenderSlice();
        }

        UnifiedBatch? unified = m_unifiedPipeline.IsValid ? Unify(batch, width, height) : null;

        uint vertexBytes = (uint)(batch.Vertices.Count * VGRenderVertex.SizeInBytes);
        uint indexBytes = (uint)((unified?.Indices.Count ?? batch.Indices.Count) * sizeof(uint));

        // What follows the slice's ordinary vertices in the same buffer: its boxes, or the unified
        // pipeline's own vertices (the boxes among them) and then a key for each vertex.
        uint extraBytes = (unified != null)
            ? (uint)(unified.ExtraVertices.Count * VGRenderVertex.SizeInBytes)
            : (uint)(batch.BoxVertices.Count * VGBoxVertex.SizeInBytes);
        uint keyBytes = (uint)((unified?.Keys.Count ?? 0) * UnifiedVertexKey.SizeInBytes);
        uint recordOffset = m_frameRecordOffsets[frameIndex];
        uint recordCount = (uint)(unified?.Records.Count ?? 0);
        uint vertexOffset = m_frameVertexOffsets[frameIndex];
        uint indexOffset = m_frameIndexOffsets[frameIndex];
        uint uniformSlot = m_frameUniformSlotCount[frameIndex];

        // A HARD cap rather than a growable one: a slot is per surface, and past two hundred and
        // fifty six surfaces something else has gone wrong.
        if (uniformSlot >= MaxUniformSlots)
        {
            LogUniformSlotsExhausted();
            return new VGRenderSlice();
        }

        if (!FitsOrGrows(frameIndex, vertexOffset, vertexBytes + extraBytes + keyBytes,
            indexOffset, indexBytes)
            || !RecordsFitOrGrow(frameIndex, recordOffset + recordCount))
        {
            return new VGRenderSlice();
        }

        int commandStart = m_drawCommands.Count;
        int textureBase = m_batchTextures.Count;

        // The slice's layers: each kept to its parent (the canvas for the outermost), given a
        // uniform slot of its own (its projection over its bounds) and a target size. Parents go
        // first, by nesting depth: a backdrop blur makes a layer the parent of earlier ones.
        int layerBase = m_layers.Count;
        uint nextUniformSlot = uniformSlot + 1;
        List<int> order = m_layerOrder;
        order.Clear();
        for (int l = 0; l < batch.Layers.Count; l++)
        {
            PreparedLayer prepared = new PreparedLayer();
            for (int p = batch.Layers[l].Parent;
                (p >= 0) && (prepared.Depth <= batch.Layers.Count);
                p = batch.Layers[p].Parent)
            {
                prepared.Depth++;
            }

            m_layers.Add(prepared);
            order.Add(l);
        }

        // A stable insertion sort by depth: layers are few.
        for (int i = 1; i < order.Count; i++)
        {
            for (int j = i;
                (j > 0) && (m_layers[layerBase + order[j - 1]].Depth
                    > m_layers[layerBase + order[j]].Depth);
                j--)
            {
                (order[j - 1], order[j]) = (order[j], order[j - 1]);
            }
        }

        // Through a span, because a List's indexer hands back a copy of a struct element.
        Span<PreparedLayer> layers = CollectionsMarshal.AsSpan(m_layers);
        foreach (int l in order)
        {
            VGLayer source = batch.Layers[l];
            ref PreparedLayer layer = ref layers[layerBase + l];
            layer.Parent = (source.Parent >= 0) ? (source.Parent + layerBase) : -1;
            Rectangle outer = new Rectangle(0.0f, 0.0f, width, height);
            bool parentValid = true;
            if (layer.Parent >= 0)
            {
                outer = layers[layer.Parent].Bounds;
                parentValid = layers[layer.Parent].Valid;
            }

            float x0 = Max(source.Bounds.X, outer.X);
            float y0 = Max(source.Bounds.Y, outer.Y);
            float x1 = Min(source.Bounds.X + source.Bounds.Width, outer.X + outer.Width);
            float y1 = Min(source.Bounds.Y + source.Bounds.Height, outer.Y + outer.Height);
            layer.Bounds = new Rectangle(x0, y0, Max(0.0f, x1 - x0), Max(0.0f, y1 - y0));
            layer.Width = (uint)layer.Bounds.Width;
            layer.Height = (uint)layer.Bounds.Height;
            layer.TargetWidth = RoundUpToBucket(layer.Width);
            layer.TargetHeight = RoundUpToBucket(layer.Height);

            // A blur, in place or a backdrop's copy, takes two more slots, across then down;
            // without its pipeline, none.
            layer.Blur = m_blurPipeline.IsValid ? source.Blur : 0.0f;
            layer.BackdropBlur = m_blurPipeline.IsValid ? source.BackdropBlur : 0.0f;
            bool blurs = (layer.Blur > 0.0f) || (layer.BackdropBlur > 0.0f);
            uint slots = blurs ? 3u : 1u;
            bool slotsRemaining = (nextUniformSlot + slots) <= MaxUniformSlots;
            if (!slotsRemaining)
            {
                LogUniformSlotsExhausted();
            }

            layer.Valid = parentValid && (layer.Width > 0) && (layer.Height > 0) && slotsRemaining;
            if (layer.Valid)
            {
                layer.UniformOffset = nextUniformSlot * UniformSlotSize;
                nextUniformSlot++;
                if (blurs)
                {
                    layer.BlurUniformOffset = nextUniformSlot * UniformSlotSize;
                    nextUniformSlot += 2;
                }
            }
        }

        UploadedGeometry geometry = new UploadedGeometry(batch.Revision, batch.Vertices.Count,
            batch.Indices.Count, batch.BoxVertices.Count, vertexOffset, indexOffset, uniformSlot,
            width, height, recordOffset);
        UploadGeometry(batch, unified, frameIndex, geometry, vertexBytes, extraBytes,
            layers[layerBase..]);

        // The commands index into a SHARED texture list, so their indices are rebased.
        m_batchTextures.AddRange(batch.Textures);
        if (unified != null)
        {
            foreach (UnifiedDraw original in unified.Draws)
            {
                UnifiedDraw draw = original;
                draw.Textures = draw.Textures.Offset(textureBase);
                AddDrawCommand(draw.Command, textureBase, layerBase);
                m_unifiedDraws.Add(draw);
            }
        }
        else
        {
            foreach (VGCommand command in batch.Commands)
            {
                AddDrawCommand(command, textureBase, layerBase);
                m_unifiedDraws.Add(default);
            }
        }

        VGUniforms uniforms = new VGUniforms
        {
            Projection = OrthoOffCenter(width, height),
            DistanceFieldPixelRange = batch.DistanceFieldPixelRange,
            DistanceFieldAtlasWidth = batch.DistanceFieldAtlasWidth,
            DistanceFieldAtlasHeight = batch.DistanceFieldAtlasHeight,
            BlendSpace = (m_targetConfig.BlendSpace == VGBlendSpace.Encoded) ? 1.0f : 0.0f,
            RecordBase = recordOffset,
        };

        uint uniformOffset = uniformSlot * UniformSlotSize;
        WriteValue(m_uniformBuffers[frameIndex], uniformOffset, uniforms);
        for (int l = layerBase; l < layers.Length; l++)
        {
            PreparedLayer layer = layers[l];
            if (!layer.Valid)
            {
                continue;
            }

            uniforms.Projection = OrthoOffCenter(layer.Bounds.X, layer.Bounds.Y, layer.Width,
                layer.Height);
            WriteValue(m_uniformBuffers[frameIndex], layer.UniformOffset, uniforms);
            if ((layer.Blur > 0.0f) || (layer.BackdropBlur > 0.0f))
            {
                VGBlurUniforms blur = new VGBlurUniforms
                {
                    Region = new Float2((float)layer.Width / layer.TargetWidth,
                        (float)layer.Height / layer.TargetHeight),
                    Sigma = Max(layer.Blur, layer.BackdropBlur),
                };

                blur.Radius = Ceil(3.0f * blur.Sigma);
                blur.Step = new Float2(1.0f / layer.TargetWidth, 0.0f); // across
                WriteValue(m_uniformBuffers[frameIndex], layer.BlurUniformOffset, blur);
                blur.Step = new Float2(0.0f, 1.0f / layer.TargetHeight); // down
                WriteValue(m_uniformBuffers[frameIndex],
                    layer.BlurUniformOffset + UniformSlotSize, blur);
            }
        }

        for (int index = textureBase; index < m_batchTextures.Count; index++)
        {
            if (unified != null)
            {
                // Its pixels now, outside the pass; the groups are built for the sets drawn.
                _ = GetOrCreateCachedTexture(m_batchTextures[index]);
            }
            else
            {
                UpdateTextureBindGroup(index, frameIndex, VGGradientSpread.Pad);
            }
        }

        m_frameVertexOffsets[frameIndex] = vertexOffset + vertexBytes + extraBytes + keyBytes;
        m_frameIndexOffsets[frameIndex] = indexOffset + indexBytes;
        m_frameRecordOffsets[frameIndex] = recordOffset + recordCount;
        m_frameUniformSlotCount[frameIndex] = nextUniformSlot;

        VGRenderSlice slice = new VGRenderSlice
        {
            VertexByteOffset = vertexOffset,
            IndexByteOffset = indexOffset,
            BoxVertexByteOffset = vertexOffset + vertexBytes,
            KeyByteOffset = vertexOffset + vertexBytes + extraBytes,
            UniformByteOffset = uniformOffset,
            DrawCommandStart = commandStart,
            DrawCommandCount = m_drawCommands.Count - commandStart,
            TextureStart = textureBase,
            ClippedOut = unified?.ClippedOut ?? 0,
            LayerStart = layerBase,
            LayerCount = m_layers.Count - layerBase,
            IsValid = true,
        };

        return slice;
    }

    /// One of a slice's commands, its indices rebased onto the frame's shared lists.
    private void AddDrawCommand(VGCommand command, int textureBase, int layerBase)
    {
        if (command.TextureIndex >= 0)
        {
            command.TextureIndex += textureBase;
        }

        if (command.Layer >= 0)
        {
            command.Layer += layerBase;
        }

        if (command.CompositeLayer >= 0)
        {
            command.CompositeLayer += layerBase;
        }

        m_drawCommands.Add(command);
    }

    /// `batch` rebuilt for the unified pipeline, as an earlier Prepare left it while it is
    /// unchanged.
    private UnifiedBatch Unify(VGBatch batch, uint width, uint height)
    {
        UnifiedBatch? unified = null;
        foreach (UnifiedBatch known in m_unifiedBatches)
        {
            if (ReferenceEquals(known.Source, batch))
            {
                unified = known;
                break;
            }
        }

        if (unified == null)
        {
            unified = new UnifiedBatch(batch);
            m_unifiedBatches.Add(unified);
        }

        unified.Update(width, height, m_targetConfig.BlendSpace == VGBlendSpace.Encoded);
        unified.LastUsed = ++m_unifiedPrepares;
        return unified;
    }

    /// Writes `batch`'s geometry where `geometry` says, unless the slot holds exactly that already.
    private void UploadGeometry(VGBatch batch, UnifiedBatch? unified, int frameIndex,
        UploadedGeometry geometry, uint vertexBytes, uint extraBytes,
        ReadOnlySpan<PreparedLayer> layers)
    {
        List<UploadedGeometry> uploads = m_frameUploads[frameIndex];
        int slice = m_frameSliceCount[frameIndex]++;
        if ((slice < uploads.Count) && (uploads[slice] == geometry))
        {
            return;
        }

        // What follows in the buffers may be written over, so it is no longer known.
        if (slice < uploads.Count)
        {
            uploads.RemoveRange(slice, uploads.Count - slice);
        }

        GeometryUploadCount++;
        bool written = WriteVertices(batch, m_vertexBuffers[frameIndex], geometry.VertexOffset,
            layers);
        uint extraOffset = geometry.VertexOffset + vertexBytes;
        List<uint> indices = batch.Indices;
        if (unified != null)
        {
            written &= WriteBuffer<VGVertex>(m_vertexBuffers[frameIndex], extraOffset,
                CollectionsMarshal.AsSpan(unified.ExtraVertices));
            written &= WriteBuffer<UnifiedVertexKey>(m_vertexBuffers[frameIndex],
                extraOffset + extraBytes, CollectionsMarshal.AsSpan(unified.Keys));
            written &= WriteBuffer<Float4>(m_recordBuffers[frameIndex],
                (ulong)geometry.RecordOffset * RecordSize,
                CollectionsMarshal.AsSpan(unified.Records));
            indices = unified.Indices;
        }
        else
        {
            written &= WriteBuffer<VGBoxVertex>(m_vertexBuffers[frameIndex], extraOffset,
                CollectionsMarshal.AsSpan(batch.BoxVertices));
        }

        // Verbatim: they are relative to the slice's own vertex base, which the vertex buffer
        // offset supplies.
        written &= WriteBuffer<uint>(m_indexBuffers[frameIndex], geometry.IndexOffset,
            CollectionsMarshal.AsSpan(indices));

        // Only at its own place in the list: a slice after one that failed is not remembered.
        if (written && (uploads.Count == slice))
        {
            uploads.Add(geometry);
        }
    }

    /// Dispatches a slice's draws over the whole target.
    public void Render(IRenderPassEncoder renderPass, uint width, uint height, int frameIndex,
        VGRenderSlice slice) => Render(renderPass, 0, 0, width, height, frameIndex, slice);

    /// Dispatches a slice's draws into a VIEWPORT SUB RECTANGLE of the pass's target.
    ///
    /// Content coordinates map to the rectangle at the given origin, and every scissor, the
    /// default one included, is clamped to it. The slice must have been prepared with the same
    /// extent, because that is what its projection was built from.
    public void Render(IRenderPassEncoder renderPass, int viewportX, int viewportY, uint width,
        uint height, int frameIndex, VGRenderSlice slice)
    {
        m_lastRenderStats = new VGRenderStats
        {
            ClippedOut = slice.ClippedOut,
        };

        if (!slice.IsValid || (slice.DrawCommandCount == 0))
        {
            return;
        }

        DrawCommands(renderPass, frameIndex, slice, -1, viewportX, viewportY, width, height,
            slice.UniformByteOffset, 0.0f, 0.0f, ref m_lastRenderStats);
    }

    /// Draws the slice's offscreen layers (VGContext.PushLayer) into targets of their own, each in
    /// a pass of its own, innermost first, so the slice's Render can composite them.
    ///
    /// Call it after Prepare and before the pass Render draws into, since passes do not nest. A
    /// layer this does not draw (no target, or no layer composite shader) has its composite
    /// skipped.
    public void RenderLayers(ICommandEncoder encoder, int frameIndex, VGRenderSlice slice)
    {
        m_lastLayerStats = new VGRenderStats();
        if (!slice.IsValid || (slice.LayerCount == 0) || !m_layerPipeline.IsValid)
        {
            return;
        }

        // A parent draws its children's composites, so the deepest layers go first.
        List<int> order = m_layerOrder;
        order.Clear();
        for (int l = slice.LayerStart; l < slice.LayerStart + slice.LayerCount; l++)
        {
            order.Add(l);
        }

        for (int i = 1; i < order.Count; i++)
        {
            for (int j = i;
                (j > 0) && (m_layers[order[j - 1]].Depth < m_layers[order[j]].Depth);
                j--)
            {
                (order[j - 1], order[j]) = (order[j], order[j - 1]);
            }
        }

        Span<PreparedLayer> layers = CollectionsMarshal.AsSpan(m_layers);
        foreach (int l in order)
        {
            ref PreparedLayer layer = ref layers[l];
            if (!layer.Valid)
            {
                continue;
            }

            int targetIndex = AcquireLayerTarget(frameIndex, layer.TargetWidth,
                layer.TargetHeight, false);
            if (targetIndex < 0)
            {
                continue;
            }

            LayerTarget target = m_layerTargets[targetIndex];

            encoder.TransitionTexture(target.Color, ResourceState.Undefined,
                ResourceState.RenderTarget);
            if (target.Msaa.IsValid)
            {
                encoder.TransitionTexture(target.Msaa, ResourceState.Undefined,
                    ResourceState.RenderTarget);
            }

            if (target.DepthStencil.IsValid)
            {
                encoder.TransitionTexture(target.DepthStencil, ResourceState.Undefined,
                    ResourceState.DepthStencilWrite);
            }

            ColorAttachment color = new ColorAttachment
            {
                View = target.MsaaView.IsValid ? target.MsaaView : target.ColorView,
                ResolveTarget = target.MsaaView.IsValid
                    ? target.ColorView
                    : TextureViewHandle.Invalid,
                LoadOp = LoadOp.Clear,
                StoreOp = target.MsaaView.IsValid ? StoreOp.DontCare : StoreOp.Store,
                ClearValue = new ClearColor(0.0f, 0.0f, 0.0f, 0.0f),
            };

            RenderPassDesc desc = new RenderPassDesc();
            desc.ColorAttachments.Add(color);
            if (target.DepthStencilView.IsValid)
            {
                desc.DepthStencilAttachment = new DepthStencilAttachment
                {
                    View = target.DepthStencilView,
                    DepthLoadOp = LoadOp.Clear,
                    DepthStoreOp = StoreOp.DontCare,
                    StencilLoadOp = LoadOp.Clear,
                    StencilStoreOp = StoreOp.DontCare,
                    StencilClearValue = 0,
                };
            }

            desc.Label = "VG layer";

            IRenderPassEncoder? pass = encoder.BeginRenderPass(desc);
            if (pass == null)
            {
                continue;
            }

            DrawCommands(pass, frameIndex, slice, l, 0, 0, layer.Width, layer.Height,
                layer.UniformOffset, layer.Bounds.X, layer.Bounds.Y, ref m_lastLayerStats);
            pass.End();
            encoder.TransitionTexture(target.Color, ResourceState.RenderTarget,
                ResourceState.ShaderRead);
            if (layer.Blur > 0.0f)
            {
                BlurLayer(encoder, frameIndex, layer, targetIndex, targetIndex);
            }

            if (layer.BackdropBlur > 0.0f)
            {
                // A blurred copy for the backdrop shapes; the layer itself stays sharp.
                int copy = AcquireLayerTarget(frameIndex, layer.TargetWidth, layer.TargetHeight,
                    true);
                if ((copy >= 0) && BlurLayer(encoder, frameIndex, layer, targetIndex, copy))
                {
                    layer.BackdropTarget = copy;
                }
            }

            layer.Target = targetIndex;
            m_lastLayerStats.Layers++;
        }
    }

    // === the texture cache ===

    /// Registers a CALLER OWNED view under an image identity, so drawing that image samples the
    /// given GPU texture rather than uploading pixels.
    ///
    /// The view is not owned: the caller must unregister before destroying it. Re registering an
    /// existing key rebinds it, tearing the bind groups down to be rebuilt lazily.
    public void RegisterExternalTexture(ImageData? key, TextureViewHandle view)
    {
        if ((key == null) || !view.IsValid || (m_device == null))
        {
            return;
        }

        if (m_textureCache.TryGetValue(key, out CachedTexture? known))
        {
            for (int i = 0; i < known.BindGroups.Count; i++)
            {
                if (known.BindGroups[i].IsValid)
                {
                    BindGroupHandle group = known.BindGroups[i];
                    m_device.DestroyBindGroup(ref group);
                }

                known.BindGroups[i] = BindGroupHandle.Invalid;
            }

            ForgetUnifiedGroups(known.View);
            known.View = view;
            known.External = true;
            known.GpuTexture = TextureHandle.Invalid;

            // An explicit re-register REFRESHES the identity, which is how a caller says the key
            // now means something new.
            known.SourceId = key.InstanceId;
            return;
        }

        CachedTexture cached = new CachedTexture
        {
            Source = key,
            SourceId = key.InstanceId,
            View = view,
            External = true,
        };

        Resize(cached.BindGroups, m_frameCount * SpreadCount);
        m_textureCache[key] = cached;
    }

    /// Drops a registered external view, tearing down its bind groups but never the caller's own
    /// view or texture. Safe for an unknown key.
    public void UnregisterExternalTexture(ImageData? key)
    {
        if (key == null)
        {
            return;
        }

        if (m_textureCache.Remove(key, out CachedTexture? entry))
        {
            DisposeCachedTexture(entry);
        }
    }

    public bool IsExternalTextureRegistered(ImageData? key)
    {
        if (key == null)
        {
            return false;
        }

        return m_textureCache.TryGetValue(key, out CachedTexture? cached) && cached.External;
    }

    /// Drops the entry for a key, which is an IDENTITY and is never dereferenced.
    ///
    /// Its GPU objects are destroyed, the device keeping them while frames in flight use them. An
    /// external entry is untouched: its owner invalidates it.
    public void EvictCachedTexture(ImageData? key)
    {
        if (key == null)
        {
            return;
        }

        if (!m_textureCache.TryGetValue(key, out CachedTexture? cached) || cached.External)
        {
            return;
        }

        // A submitted frame may still bind its groups: the device keeps them until it has run.
        DisposeCachedTexture(cached);
        m_textureCache.Remove(key);
    }

    public void ClearTextureCache()
    {
        foreach (CachedTexture cached in m_textureCache.Values)
        {
            DisposeCachedTexture(cached);
        }

        m_textureCache.Clear();
    }

    public void Dispose()
    {
        if (m_device == null)
        {
            return;
        }

        ClearTextureCache();
        foreach (LayerTarget target in m_layerTargets)
        {
            DisposeLayerTarget(target);
        }

        m_layerTargets.Clear();
        m_layers.Clear();

        DestroyBuffers(m_uniformBuffers);
        DestroyBuffers(m_indexBuffers);
        DestroyBuffers(m_vertexBuffers);
        DestroyUnifiedGroups();
        DestroyBuffers(m_recordBuffers);
        m_unifiedBatches.Clear();

        for (int b = 0; b < BlendVariantCount; b++)
        {
            for (int k = 0; k < PipelineKinds.Count; k++)
            {
                DestroyPipeline(ref m_blendPipelines[b, k]);
            }
        }

        for (int b = 0; b < ClippedBlendCount; b++)
        {
            for (int k = 0; k < PipelineKinds.Count; k++)
            {
                DestroyPipeline(ref m_clippedPipelines[b, k]);
            }
        }

        DestroyPipeline(ref m_clippedWriteNonZero);
        DestroyPipeline(ref m_clippedWriteEvenOdd);
        DestroyPipeline(ref m_clipApplyPipeline);
        DestroyPipeline(ref m_clipClearPipeline);
        DestroyPipeline(ref m_pipeline);
        DestroyPipeline(ref m_distanceFieldPipeline);
        DestroyPipeline(ref m_gradRadialPipeline);
        DestroyPipeline(ref m_gradConicPipeline);
        DestroyPipeline(ref m_boxShadowPipeline);
        DestroyPipeline(ref m_boxPipeline);
        DestroyPipeline(ref m_layerPipeline);
        DestroyPipeline(ref m_blurPipeline);
        DestroyPipeline(ref m_unifiedPipeline);
        DestroyPipeline(ref m_stencilWriteNonZero);
        DestroyPipeline(ref m_stencilWriteEvenOdd);
        DestroyPipeline(ref m_coverPipeline);
        DestroyPipeline(ref m_coverGradRadialPipeline);
        DestroyPipeline(ref m_coverGradConicPipeline);

        if (m_unifiedPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_unifiedPipelineLayout);
        }

        if (m_unifiedBindGroupLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_unifiedBindGroupLayout);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_bindGroupLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_bindGroupLayout);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_samplerRepeat.IsValid)
        {
            m_device.DestroySampler(ref m_samplerRepeat);
        }

        if (m_samplerMirror.IsValid)
        {
            m_device.DestroySampler(ref m_samplerMirror);
        }

        m_initialized = false;
        m_device = null;
    }

    private Result CreateStencilPipelines(ShaderModuleHandle vertexShader,
        ShaderModuleHandle fragmentShader, ShaderModuleHandle gradRadial,
        ShaderModuleHandle gradConic)
    {
        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.WriteNonZero)
            .TryGetValue(out m_stencilWriteNonZero))
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.WriteEvenOdd)
            .TryGetValue(out m_stencilWriteEvenOdd))
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.Cover)
            .TryGetValue(out m_coverPipeline))
        {
            return ErrorCode.Unknown;
        }

        // A cover per fragment variant, so a gradient fill covers with its own exact per pixel
        // shader rather than an approximation.
        if (gradRadial.IsValid
            && !CreatePipeline(vertexShader, gradRadial, StencilRole.Cover)
                .TryGetValue(out m_coverGradRadialPipeline))
        {
            return ErrorCode.Unknown;
        }

        if (gradConic.IsValid
            && !CreatePipeline(vertexShader, gradConic, StencilRole.Cover)
                .TryGetValue(out m_coverGradConicPipeline))
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.ClipApply)
            .TryGetValue(out m_clipApplyPipeline))
        {
            return ErrorCode.Unknown;
        }

        if (!CreatePipeline(vertexShader, fragmentShader, StencilRole.ClipClear)
            .TryGetValue(out m_clipClearPipeline))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// A frame's uniform slots ran out: the slice or layer asking draws nothing. Said once.
    private void LogUniformSlotsExhausted()
    {
        if (!m_uniformSlotsWarned)
        {
            m_uniformSlotsWarned = true;
            GlobalLogger.Log(LogLevel.Warning,
                $"VG: the uniform slots are full ({MaxUniformSlots} a frame); surfaces and layers past them are dropped this frame");
        }
    }

    /// Whether this slice fits. When it does not, the TARGET capacity is raised and the slice
    /// skipped: the growth happens at the next BeginFrame, when the slot is free.
    ///
    /// One frame may blank during a growth step and then render, rather than the surface staying
    /// blank for as long as the large draw list persists.
    private bool FitsOrGrows(int frameIndex, uint vertexOffset, uint vertexBytes,
        uint indexOffset, uint indexBytes)
    {
        uint capacity = (uint)m_frameVertexCapacity[frameIndex];
        uint maxVertexBytes = capacity * VGRenderVertex.SizeInBytes;

        // The index capacity always tracks three per vertex, which is one index per triangle
        // corner.
        uint maxIndexBytes = capacity * 3 * sizeof(uint);

        if (((vertexOffset + vertexBytes) <= maxVertexBytes)
            && ((indexOffset + indexBytes) <= maxIndexBytes))
        {
            return true;
        }

        // The index buffer holds three indices a vertex of capacity, so the target covers both:
        // one from the vertices alone never grew a list whose indices overflowed first.
        uint neededForVertices =
            ((vertexOffset + vertexBytes) / VGRenderVertex.SizeInBytes) + 1;
        uint neededIndices = (indexOffset + indexBytes) / sizeof(uint);
        uint neededForIndices = (neededIndices + 2) / 3;
        uint needed = uint.Max(neededForVertices, neededForIndices);
        if (needed > MaxVertexCapacity)
        {
            // Once, so a persistently oversized draw list does not flood the log.
            if (!m_capacityWarned)
            {
                m_capacityWarned = true;
                GlobalLogger.Log(LogLevel.Warning,
                    $"VG: a draw list needs {needed} vertices, past the {MaxVertexCapacity} ceiling. The surface will not fully render this frame.");
            }

            return false;
        }

        int want = m_targetVertexCapacity;
        while (((uint)want < needed) && (want < MaxVertexCapacity))
        {
            want *= 2;
        }

        if (want > m_targetVertexCapacity)
        {
            m_targetVertexCapacity = want;
        }

        return false;
    }

    // === rendering ===

    /// Dispatches the slice's commands that draw into `layer` (-1: the pass's own target) into the
    /// active pass: content coordinates offset by the origin (a layer's bounds) map to the
    /// viewport, through the projection at `uniformOffset`.
    private void DrawCommands(IRenderPassEncoder renderPass, int frameIndex, VGRenderSlice slice,
        int layer, int viewportX, int viewportY, uint width, uint height, uint uniformOffset,
        float originX, float originY, ref VGRenderStats stats)
    {
        renderPass.SetViewport(viewportX, viewportY, width, height, 0.0f, 1.0f);
        renderPass.SetPipeline(m_pipeline);
        renderPass.SetVertexBuffer(0, m_vertexBuffers[frameIndex], slice.VertexByteOffset);
        renderPass.SetIndexBuffer(m_indexBuffers[frameIndex], IndexFormat.UInt32,
            slice.IndexByteOffset);

        if (m_unifiedPipeline.IsValid)
        {
            renderPass.SetVertexBuffer(1, m_vertexBuffers[frameIndex], slice.KeyByteOffset);
        }

        Span<uint> dynamicOffsets = [uniformOffset];

        // The unified pipeline's group, none while the other layout's is bound.
        BindGroupHandle currentUnifiedGroup = BindGroupHandle.Invalid;

        // A sentinel below every valid index, so the first command always binds.
        int currentTextureIndex = -2;
        VGGradientSpread currentSpread = VGGradientSpread.Pad;
        RenderPipelineHandle currentPipeline = m_pipeline;
        int currentStencilRef = -1;

        // None set yet, so the first command always sets its own.
        ScissorRect? currentScissor = null;

        // The vertex buffer sits at the slice's boxes.
        bool boxesBound = false;

        if (m_coverPipeline.IsValid)
        {
            renderPass.SetStencilReference(0);
            currentStencilRef = 0;
        }

        int commandEnd = slice.DrawCommandStart + slice.DrawCommandCount;
        for (int i = slice.DrawCommandStart; i < commandEnd; i++)
        {
            VGCommand command = m_drawCommands[i];
            if ((command.IndexCount == 0) || (command.Layer != layer))
            {
                continue;
            }

            // A layer's composite samples the target RenderLayers drew it into; none, no draw. A
            // Layer mode draw with no layer samples its own texture (a premultiplied image).
            BindGroupHandle compositeGroup = BindGroupHandle.Invalid;
            if ((command.DrawMode == VGDrawMode.Layer) && (command.CompositeLayer >= 0))
            {
                bool known = command.CompositeLayer < m_layers.Count;
                int target = !known
                    ? -1
                    : (command.Backdrop
                        ? m_layers[command.CompositeLayer].BackdropTarget
                        : m_layers[command.CompositeLayer].Target);
                if ((target < 0) || !m_layerTargets[target].BindGroup.IsValid)
                {
                    stats.Skipped++;
                    continue;
                }

                compositeGroup = m_layerTargets[target].BindGroup;
            }

            // A stencil phase command with no pipeline is SKIPPED entirely. A context should not
            // emit one without stencil support, but a stale batch must not draw its winding fans
            // as visible colour.
            bool isUnified = m_unifiedDraws[i].IsUnified;
            RenderPipelineHandle pipeline = isUnified
                ? UnifiedPipelineFor(command)
                : PipelineFor(command);
            if (!pipeline.IsValid)
            {
                stats.Skipped++;
                continue;
            }

            if (pipeline != currentPipeline)
            {
                // The bind group stays: every pipeline but the unified one is built over the one
                // layout (m_pipelineLayout), and a swap under the same layout keeps what is bound.
                renderPass.SetPipeline(pipeline);
                currentPipeline = pipeline;
            }

            if (m_coverPipeline.IsValid || m_clipApplyPipeline.IsValid)
            {
                // The clip bit whenever the mask is involved: a clipped draw tests against it, and
                // the apply replaces with it. Zero otherwise, which is what an unclipped cover
                // compares against and what the clear replaces with.
                bool wantsClipRef = (command.ClipMode == VGClipMode.Stencil)
                    || (command.FillPhase == VGFillPhase.ClipApply);
                int wantedRef = wantsClipRef ? ClipBit : 0;
                if (wantedRef != currentStencilRef)
                {
                    renderPass.SetStencilReference((uint)wantedRef);
                    currentStencilRef = wantedRef;
                }
            }

            if (isUnified)
            {
                BindGroupHandle group = GetUnifiedGroup(m_unifiedDraws[i].Textures, frameIndex,
                    slice.TextureStart);
                if (!group.IsValid)
                {
                    stats.Skipped++;
                    continue;
                }

                if (group != currentUnifiedGroup)
                {
                    renderPass.SetBindGroup(0, group, dynamicOffsets);
                    currentUnifiedGroup = group;
                }

                // Over the other layout, so the other pipelines' next draw binds its own again.
                currentTextureIndex = -2;
            }
            else if (compositeGroup.IsValid)
            {
                renderPass.SetBindGroup(0, compositeGroup, dynamicOffsets);
                currentUnifiedGroup = BindGroupHandle.Invalid;

                // The next texture draw binds its own again.
                currentTextureIndex = -2;
            }
            else if ((command.TextureIndex != currentTextureIndex)
                || (command.GradientSpread != currentSpread))
            {
                BindGroupHandle bindGroup = GetBindGroupForTexture(command.TextureIndex,
                    frameIndex, command.GradientSpread);
                if (bindGroup.IsValid)
                {
                    renderPass.SetBindGroup(0, bindGroup, dynamicOffsets);
                }

                currentTextureIndex = command.TextureIndex;
                currentSpread = command.GradientSpread;
                currentUnifiedGroup = BindGroupHandle.Invalid;
            }

            // A layer's clips are in canvas coordinates; its target starts at its bounds.
            command.ClipRect.X -= originX;
            command.ClipRect.Y -= originY;
            if (!TryGetScissor(command, viewportX, viewportY, width, height,
                out ScissorRect scissor))
            {
                stats.ClippedOut++;
                continue;
            }

            // The scissor is pass state rather than per draw, so it is set only where it differs.
            if (currentScissor != scissor)
            {
                renderPass.SetScissor(scissor.X, scissor.Y, scissor.Width, scissor.Height);
                currentScissor = scissor;
                stats.Scissors++;
            }

            // Analytic boxes draw unindexed from their own part of the vertex buffer.
            bool isBox = command.DrawMode == VGDrawMode.Box;
            if (isBox != boxesBound)
            {
                renderPass.SetVertexBuffer(0, m_vertexBuffers[frameIndex],
                    isBox ? slice.BoxVertexByteOffset : slice.VertexByteOffset);
                boxesBound = isBox;
            }

            if (isBox)
            {
                renderPass.Draw((uint)command.IndexCount, 1, (uint)command.StartIndex, 0);
            }
            else
            {
                renderPass.DrawIndexed((uint)command.IndexCount, 1, (uint)command.StartIndex, 0,
                    0);
            }

            stats.Drawn++;
        }
    }

    /// The scissor `command` draws under; false for a clip that leaves nothing of the target (an
    /// empty rect, or one wholly off it), whose draw is not issued: an empty scissor under a non
    /// empty viewport is a validation warning on D3D12.
    private static bool TryGetScissor(VGCommand command, int viewportX, int viewportY, uint width,
        uint height, out ScissorRect scissor)
    {
        // Scissored: a rectangle clip alone, or one inside a path clip (with the stencil).
        bool scissored = (command.ClipMode == VGClipMode.Scissor)
            || ((command.ClipMode == VGClipMode.Stencil) && command.Scissored);
        if (!scissored)
        {
            // The whole viewport: an earlier command may have narrowed it.
            scissor = new ScissorRect
            {
                X = viewportX,
                Y = viewportY,
                Width = width,
                Height = height,
            };

            return true;
        }

        // A degenerate clip hides everything, which is what it asked for.
        if ((command.ClipRect.Width <= 0.0f) || (command.ClipRect.Height <= 0.0f))
        {
            scissor = default;
            return false;
        }

        scissor = ComputeScissor(command.ClipRect, viewportX, viewportY, width, height);
        return (scissor.Width != 0) && (scissor.Height != 0);
    }

    private CachedTexture? GetOrCreateCachedTexture(ImageData? texture)
    {
        if ((texture == null) || (m_device == null))
        {
            return null;
        }

        if (m_textureCache.TryGetValue(texture, out CachedTexture? found))
        {
            if (found.SourceId == texture.InstanceId)
            {
                return found;
            }

            // The same key with a DIFFERENT instance id, which is what a caller that
            // re-registered an external view under it has said. Without the id check this would
            // serve the stale texture.
            if (found.External)
            {
                return null; // Its owner must re-register.
            }

            // Disposed of (the device keeps its GPU objects while frames in flight use them), and
            // a fresh one built below.
            DisposeCachedTexture(found);
            m_textureCache.Remove(texture);
        }

        Span<byte> pixels = texture.PixelData;
        if (pixels.IsEmpty)
        {
            return null;
        }

        uint width = texture.Width;
        uint height = texture.Height;
        TextureFormat format = TextureFormatUtils.Convert(texture.Format, texture.ColorSpace);

        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = format,
            Width = width,
            Height = height,
            Depth = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "VG cached texture",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle gpuTexture))
        {
            return null;
        }

        if (m_queue != null
            && m_queue.CreateTransferBatch().TryGetValue(out ITransferBatch? transfer))
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = width * PixelFormats.BytesPerPixel(texture.Format),
                RowsPerImage = height,
            };

            transfer.WriteTexture(gpuTexture, pixels, layout, new Extent3D(width, height, 1));
            _ = transfer.Submit();
            ITransferBatch? doomedBatch = transfer;
            m_queue.DestroyTransferBatch(ref doomedBatch);
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = format,
        };

        if (!m_device.CreateTextureView(gpuTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            TextureHandle doomed = gpuTexture;
            m_device.DestroyTexture(ref doomed);
            return null;
        }

        CachedTexture cached = new CachedTexture
        {
            Source = texture,
            SourceId = texture.InstanceId,
            GpuTexture = gpuTexture,
            View = view,
        };

        Resize(cached.BindGroups, m_frameCount * SpreadCount);
        m_textureCache[texture] = cached;
        return cached;
    }

    /// The texture's cache entry with its bind group for (frame, spread) built; null when the
    /// texture has no GPU view.
    private CachedTexture? UpdateTextureBindGroup(int textureIndex, int frameIndex,
        VGGradientSpread spread)
    {
        if ((textureIndex >= m_batchTextures.Count) || (m_device == null))
        {
            return null;
        }

        ImageData texture = m_batchTextures[textureIndex];
        CachedTexture? cached = GetOrCreateCachedTexture(texture);
        if ((cached == null) || !cached.View.IsValid)
        {
            return null;
        }

        int slot = (frameIndex * SpreadCount) + (int)spread;
        if (cached.BindGroups[slot].IsValid)
        {
            return cached;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_uniformBuffers[frameIndex], 0,
                (ulong)Marshal.SizeOf<VGUniforms>()),
            BindGroupEntry.TextureEntry(cached.View),
            BindGroupEntry.SamplerEntry(SamplerForSpread(spread)),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_bindGroupLayout,
            Entries = entries,
        };

        if (m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle group))
        {
            cached.BindGroups[slot] = group;
        }

        return cached;
    }

    private BindGroupHandle GetBindGroupForTexture(int textureIndex, int frameIndex,
        VGGradientSpread spread)
    {
        if (m_batchTextures.Count == 0)
        {
            return BindGroupHandle.Invalid;
        }

        // A solid draw names no texture and samples the white one at index zero.
        int effectiveIndex = (textureIndex < 0) ? 0 : textureIndex;
        if (effectiveIndex >= m_batchTextures.Count)
        {
            return BindGroupHandle.Invalid;
        }

        // The padded groups were built during Prepare; the rarer repeat and mirror ones build on
        // first use, which is a device call and legal while the pass records.
        CachedTexture? cached = UpdateTextureBindGroup(effectiveIndex, frameIndex, spread);
        if (cached == null)
        {
            return BindGroupHandle.Invalid;
        }

        return cached.BindGroups[(frameIndex * SpreadCount) + (int)spread];
    }

    private void DisposeCachedTexture(CachedTexture cached)
    {
        if (m_device == null)
        {
            return;
        }

        for (int i = 0; i < cached.BindGroups.Count; i++)
        {
            if (!cached.BindGroups[i].IsValid)
            {
                continue;
            }

            BindGroupHandle group = cached.BindGroups[i];
            m_device.DestroyBindGroup(ref group);
            cached.BindGroups[i] = BindGroupHandle.Invalid;
        }

        ForgetUnifiedGroups(cached.View);

        // The view and the texture belong to the caller.
        if (cached.External)
        {
            return;
        }

        if (cached.View.IsValid)
        {
            TextureViewHandle view = cached.View;
            m_device.DestroyTextureView(ref view);
            cached.View = TextureViewHandle.Invalid;
        }

        if (cached.GpuTexture.IsValid)
        {
            TextureHandle texture = cached.GpuTexture;
            m_device.DestroyTexture(ref texture);
            cached.GpuTexture = TextureHandle.Invalid;
        }
    }

    // === pipelines ===

    /// The pipeline a command draws with, or invalid when it needs one that was never built.
    private RenderPipelineHandle PipelineFor(VGCommand command)
    {
        bool blended = command.BlendMode != VGBlendMode.Normal;
        bool clipped = command.ClipMode == VGClipMode.Stencil;

        switch (command.FillPhase)
        {
            case VGFillPhase.ClipApply:
                // Invalid means the stencil families were never configured, and the caller skips
                // the command.
                return m_clipApplyPipeline;

            case VGFillPhase.ClipClear:
                return m_clipClearPipeline;

            case VGFillPhase.StencilWrite:
                // Colour masked, so the BLEND is irrelevant. The clip is not: a clipped fill must
                // only accumulate winding inside the mask.
                if (clipped)
                {
                    return (command.FillRule == FillRule.EvenOdd)
                        ? ClippedWrite(StencilRole.WriteEvenOdd, ref m_clippedWriteEvenOdd)
                        : ClippedWrite(StencilRole.WriteNonZero, ref m_clippedWriteNonZero);
                }

                return (command.FillRule == FillRule.EvenOdd)
                    ? m_stencilWriteEvenOdd
                    : m_stencilWriteNonZero;

            case VGFillPhase.StencilCover:
                if (!m_coverPipeline.IsValid)
                {
                    return RenderPipelineHandle.Invalid;
                }

                if ((command.DrawMode == VGDrawMode.GradientRadial)
                    && m_coverGradRadialPipeline.IsValid)
                {
                    return (blended || clipped)
                        ? Variant(PipelineKind.CoverRadial, command.BlendMode, clipped)
                        : m_coverGradRadialPipeline;
                }

                if ((command.DrawMode == VGDrawMode.GradientConic)
                    && m_coverGradConicPipeline.IsValid)
                {
                    return (blended || clipped)
                        ? Variant(PipelineKind.CoverConic, command.BlendMode, clipped)
                        : m_coverGradConicPipeline;
                }

                return (blended || clipped)
                    ? Variant(PipelineKind.Cover, command.BlendMode, clipped)
                    : m_coverPipeline;

            case VGFillPhase.Direct:
            default:
                break;
        }

        if (command.DrawMode == VGDrawMode.Box)
        {
            // Box vertices are not VG vertices: no other pipeline can read them. SKIP when the
            // box shaders were not given (a context draws boxes analytically only when told).
            if (!m_boxPipeline.IsValid)
            {
                return RenderPipelineHandle.Invalid;
            }

            return (blended || clipped)
                ? Variant(PipelineKind.Box, command.BlendMode, clipped)
                : m_boxPipeline;
        }

        if (command.DrawMode == VGDrawMode.Layer)
        {
            // A layer target holds premultiplied colour; the default shader would multiply it
            // again. SKIP when the composite shader was not given.
            if (!m_layerPipeline.IsValid)
            {
                return RenderPipelineHandle.Invalid;
            }

            return (blended || clipped)
                ? Variant(PipelineKind.Layer, command.BlendMode, clipped)
                : m_layerPipeline;
        }

        if ((command.DrawMode == VGDrawMode.DistanceField) && m_distanceFieldPipeline.IsValid)
        {
            return (blended || clipped)
                ? Variant(PipelineKind.DistanceField, command.BlendMode, clipped)
                : m_distanceFieldPipeline;
        }

        if ((command.DrawMode == VGDrawMode.GradientRadial) && m_gradRadialPipeline.IsValid)
        {
            return (blended || clipped)
                ? Variant(PipelineKind.GradRadial, command.BlendMode, clipped)
                : m_gradRadialPipeline;
        }

        if ((command.DrawMode == VGDrawMode.GradientConic) && m_gradConicPipeline.IsValid)
        {
            return (blended || clipped)
                ? Variant(PipelineKind.GradConic, command.BlendMode, clipped)
                : m_gradConicPipeline;
        }

        if (command.DrawMode == VGDrawMode.BoxShadow)
        {
            // No substitute exists: the default shader would paint the quadrant quads as flat
            // colour over everything around the box, so SKIP when the shader was not given.
            if (!m_boxShadowPipeline.IsValid)
            {
                return RenderPipelineHandle.Invalid;
            }

            return (blended || clipped)
                ? Variant(PipelineKind.BoxShadow, command.BlendMode, clipped)
                : m_boxShadowPipeline;
        }

        return (blended || clipped)
            ? Variant(PipelineKind.Default, command.BlendMode, clipped)
            : m_pipeline;
    }

    /// The unified pipeline in a command's blend mode and stencil clip.
    private RenderPipelineHandle UnifiedPipelineFor(VGCommand command)
    {
        bool clipped = command.ClipMode == VGClipMode.Stencil;
        return ((command.BlendMode != VGBlendMode.Normal) || clipped)
            ? Variant(PipelineKind.Unified, command.BlendMode, clipped)
            : m_unifiedPipeline;
    }

    /// The pipeline for a combination, built on FIRST USE.
    ///
    /// Most content never leaves normal and unclipped, so these tables usually stay empty.
    ///
    /// A failed BLEND variant falls back to the normal pipeline, because a draw with the wrong
    /// blend beats no draw. A failed CLIPPED one returns invalid instead: drawing unclipped would
    /// paint outside the clip, which is worse than not drawing.
    private RenderPipelineHandle Variant(PipelineKind kind, VGBlendMode blendMode, bool clipped)
    {
        int kindIndex = (int)kind;
        RenderPipelineHandle existing = clipped
            ? m_clippedPipelines[(int)blendMode, kindIndex]
            : m_blendPipelines[(int)blendMode - 1, kindIndex];
        if (existing.IsValid)
        {
            return existing;
        }

        ShaderModuleHandle fragment = ShaderModuleHandle.Invalid;
        StencilRole role = StencilRole.None;

        switch (kind)
        {
            case PipelineKind.Default:
                fragment = m_fragmentModule;
                break;

            case PipelineKind.DistanceField:
                fragment = m_distanceFieldModule;
                break;

            case PipelineKind.GradRadial:
                fragment = m_gradRadialModule;
                break;

            case PipelineKind.GradConic:
                fragment = m_gradConicModule;
                break;

            case PipelineKind.Cover:
                fragment = m_fragmentModule;
                role = StencilRole.Cover;
                break;

            case PipelineKind.CoverRadial:
                fragment = m_gradRadialModule;
                role = StencilRole.Cover;
                break;

            case PipelineKind.CoverConic:
                fragment = m_gradConicModule;
                role = StencilRole.Cover;
                break;

            case PipelineKind.BoxShadow:
                fragment = m_boxShadowModule;
                break;

            case PipelineKind.Box:
                fragment = m_boxFragmentModule;
                break;

            case PipelineKind.Layer:
                fragment = m_layerFragmentModule;
                break;

            case PipelineKind.Unified:
                fragment = m_unifiedFragmentModule;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind,
                    "no fragment shader is named for this pipeline kind");
        }

        VertexLayoutKind layout = kind switch
        {
            PipelineKind.Box => VertexLayoutKind.Box,
            PipelineKind.Unified => VertexLayoutKind.Unified,
            _ => VertexLayoutKind.Shape,
        };

        ShaderModuleHandle vertex = layout switch
        {
            VertexLayoutKind.Box => m_boxVertexModule,
            VertexLayoutKind.Unified => m_unifiedVertexModule,
            _ => m_vertexModule,
        };

        bool cannotBuild = !vertex.IsValid || !fragment.IsValid
            || (clipped && (m_targetConfig.DepthStencilFormat == TextureFormat.Undefined));

        RenderPipelineHandle built = RenderPipelineHandle.Invalid;
        if (!cannotBuild
            && !CreatePipeline(vertex, fragment, role, blendMode, clipped, layout)
                .TryGetValue(out built))
        {
            built = RenderPipelineHandle.Invalid;
        }

        if (clipped)
        {
            m_clippedPipelines[(int)blendMode, kindIndex] = built;
        }
        else
        {
            m_blendPipelines[(int)blendMode - 1, kindIndex] = built;
        }

        if (built.IsValid)
        {
            return built;
        }

        // The default pipeline is a tolerable stand in for a distance field or gradient variant,
        // which degrade to flat colour, but NEVER for a box shadow (it would paint the quadrant
        // quads as flat colour over everything around the box), a box (its vertices are not VG
        // vertices), a layer composite (it would multiply premultiplied colour again), nor the
        // unified pipeline (its draws hold all of those). Skip instead.
        return (clipped || (kind == PipelineKind.BoxShadow)
            || (layout != VertexLayoutKind.Shape) || (kind == PipelineKind.Layer))
            ? RenderPipelineHandle.Invalid
            : m_pipeline;
    }

    /// The clipped write pair, built lazily because it needs a stencil attachment.
    private RenderPipelineHandle ClippedWrite(StencilRole role, ref RenderPipelineHandle slot)
    {
        if (slot.IsValid)
        {
            return slot;
        }

        if (!m_vertexModule.IsValid || !m_fragmentModule.IsValid
            || (m_targetConfig.DepthStencilFormat == TextureFormat.Undefined))
        {
            return RenderPipelineHandle.Invalid;
        }

        if (CreatePipeline(m_vertexModule, m_fragmentModule, role, VGBlendMode.Normal, true)
            .TryGetValue(out RenderPipelineHandle built))
        {
            slot = built;
            return slot;
        }

        // Skip the command rather than corrupt the mask.
        return RenderPipelineHandle.Invalid;
    }

    private Result<RenderPipelineHandle> CreatePipeline(ShaderModuleHandle vertexShader,
        ShaderModuleHandle fragmentShader, StencilRole role,
        VGBlendMode blendMode = VGBlendMode.Normal, bool clipped = false,
        VertexLayoutKind layout = VertexLayoutKind.Shape)
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        VertexAttribute[] attributes =
        [
            new VertexAttribute(VertexFormat.Float32x2, 0, 0), // position
            new VertexAttribute(VertexFormat.Float32x2, 8, 1), // texCoord (a shadow's SDF operand)
            new VertexAttribute(VertexFormat.Float32x4, 16, 2), // color
            new VertexAttribute(VertexFormat.Float32, 32, 3), // coverage (a shadow's radius)
            new VertexAttribute(VertexFormat.Float32x2, 36, 4), // effect (a glyph's edge shift)
        ];

        // An analytic box's vertex (VGBoxVertex).
        VertexAttribute[] boxAttributes =
        [
            new VertexAttribute(VertexFormat.Float32x2, 0, 0), // position
            new VertexAttribute(VertexFormat.Float32x2, 8, 1), // local
            new VertexAttribute(VertexFormat.Float32x2, 16, 2), // half size
            new VertexAttribute(VertexFormat.Float32x4, 24, 3), // radii
            new VertexAttribute(VertexFormat.Float32x4, 40, 4), // borders
            new VertexAttribute(VertexFormat.Float32x4, 56, 5), // fill
            new VertexAttribute(VertexFormat.Float32x4, 72, 6), // border top
            new VertexAttribute(VertexFormat.Float32x4, 88, 7), // border right
            new VertexAttribute(VertexFormat.Float32x4, 104, 8), // border bottom
            new VertexAttribute(VertexFormat.Float32x4, 120, 9), // border left
        ];

        bool isBox = layout == VertexLayoutKind.Box;
        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = (uint)(isBox ? VGBoxVertex.SizeInBytes : VGRenderVertex.SizeInBytes),
            Attributes = isBox ? boxAttributes : attributes,
        };

        VertexBufferLayout[] vertexBuffers = [vertexLayout];
        if (layout == VertexLayoutKind.Unified)
        {
            VertexAttribute[] keyAttributes = [new VertexAttribute(VertexFormat.Uint32x2, 0, 5)];
            VertexBufferLayout keyLayout = new VertexBufferLayout
            {
                Stride = UnifiedVertexKey.SizeInBytes,
                Attributes = keyAttributes,
            };

            vertexBuffers = [vertexLayout, keyLayout];
        }

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = m_targetFormat,
            Blend = BlendFor(blendMode),
        };

        // A colour masked pass writes only the stencil.
        if (IsColorMasked(role))
        {
            colorTarget.WriteMask = ColorWriteMask.None;
        }

        ColorTargetState[] colorTargets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = (layout == VertexLayoutKind.Unified)
                ? m_unifiedPipelineLayout
                : m_pipelineLayout,
        };

        desc.Vertex.Shader = new ProgrammableStage(vertexShader, ShaderStage.Vertex);
        desc.Vertex.Buffers = vertexBuffers;

        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(fragmentShader, ShaderStage.Fragment),
            Targets = colorTargets,
        };

        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.FrontFace = FrontFace.CCW;

        // NO culling: the winding pass needs both faces, because that is how the front and back
        // operations produce a signed count.
        desc.Primitive.CullMode = CullMode.None;
        desc.Multisample.Count = m_targetConfig.SampleCount;
        desc.Multisample.AlphaToCoverageEnabled = false;

        // Every pipeline must declare the pass's attachment when the host provides one, for
        // compatibility, with depth fully disabled: vector graphics never touch depth.
        if (m_targetConfig.DepthStencilFormat != TextureFormat.Undefined)
        {
            desc.DepthStencil = DepthStencilFor(role, clipped);
        }

        if (m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return pipeline;
        }

        return ErrorCode.Unknown;
    }

    private static bool IsColorMasked(StencilRole role)
        => (role == StencilRole.WriteNonZero) || (role == StencilRole.WriteEvenOdd)
            || (role == StencilRole.ClipApply) || (role == StencilRole.ClipClear);

    /// The blend state for a mode.
    ///
    /// PREMULTIPLIED throughout: both fragment shaders output premultiplied colour. That removes
    /// the dark halo straight alpha leaves on an antialiased edge, and the double blend seam where
    /// a fringe overlaps a join. The other modes are the premultiplied formulations, alpha aware
    /// so a fill's transparent surround leaves the destination alone.
    private static BlendState? BlendFor(VGBlendMode mode) => mode switch
    {
        VGBlendMode.Additive => BlendState.Additive,
        VGBlendMode.Multiply => new BlendState(
            new BlendComponent(BlendFactor.Dst, BlendFactor.OneMinusSrcAlpha, BlendOperation.Add),
            new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrcAlpha,
                BlendOperation.Add)),
        VGBlendMode.Screen => new BlendState(
            new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrc, BlendOperation.Add),
            new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrcAlpha,
                BlendOperation.Add)),
        VGBlendMode.Normal => BlendState.PremultipliedAlpha,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode,
            "no blend state is named for this blend mode"),
    };

    /// The stencil state for a role.
    private DepthStencilState DepthStencilFor(StencilRole role, bool clipped)
    {
        DepthStencilState state = new DepthStencilState
        {
            Format = m_targetConfig.DepthStencilFormat,
            DepthTestEnabled = false,
            DepthWriteEnabled = false,
            DepthCompare = CompareFunction.Always,
        };

        switch (role)
        {
            case StencilRole.WriteNonZero:
                // The winding accumulates in the LOW bits only, so the clip mask survives.
                // Clipped, it accumulates only where the clip bit is set.
                state.StencilEnabled = true;
                state.StencilWriteMask = WindingMask;
                state.StencilReadMask = ClipBit;
                state.StencilFront = new StencilFaceState
                {
                    Compare = clipped ? CompareFunction.Equal : CompareFunction.Always,
                    FailOp = StencilOperation.Keep,
                    DepthFailOp = StencilOperation.Keep,
                    PassOp = StencilOperation.IncrementWrap,
                };

                state.StencilBack = new StencilFaceState
                {
                    Compare = clipped ? CompareFunction.Equal : CompareFunction.Always,
                    FailOp = StencilOperation.Keep,
                    DepthFailOp = StencilOperation.Keep,
                    PassOp = StencilOperation.DecrementWrap,
                };

                break;

            case StencilRole.WriteEvenOdd:
                // Invert flips the winding bits only, which is parity rather than a count.
                state.StencilEnabled = true;
                state.StencilWriteMask = WindingMask;
                state.StencilReadMask = ClipBit;
                state.StencilFront = new StencilFaceState
                {
                    Compare = clipped ? CompareFunction.Equal : CompareFunction.Always,
                    FailOp = StencilOperation.Keep,
                    DepthFailOp = StencilOperation.Keep,
                    PassOp = StencilOperation.Invert,
                };

                state.StencilBack = state.StencilFront;
                break;

            case StencilRole.Cover:
                state.StencilEnabled = true;
                if (clipped)
                {
                    // Inside means the clip bit set AND the winding non zero, which under a full
                    // read mask is a value ABOVE the clip bit alone: the reference is Less than it
                    // (the test is reference OP stencil). Outside the clip the value is nought,
                    // which a not-equal test let through, so the cover painted wherever the clip
                    // did not reach. Replacing with the clip reference zeroes the winding and
                    // RESTORES the mask in one operation.
                    state.StencilReadMask = 0xFF;
                    state.StencilWriteMask = 0xFF;
                    state.StencilFront = new StencilFaceState
                    {
                        Compare = CompareFunction.Less,
                        FailOp = StencilOperation.Keep,
                        DepthFailOp = StencilOperation.Keep,
                        PassOp = StencilOperation.Replace,
                    };
                }
                else
                {
                    // Inside means the winding is non zero. Both the read and the zeroing write
                    // stay in the winding bits, so the clip mask is ignored and preserved.
                    //
                    // Invert only ever yields all zeroes or all ones, so this one comparison
                    // serves BOTH fill rules and the cover needs no per rule variant.
                    state.StencilReadMask = WindingMask;
                    state.StencilWriteMask = WindingMask;
                    state.StencilFront = new StencilFaceState
                    {
                        Compare = CompareFunction.NotEqual,
                        FailOp = StencilOperation.Zero,
                        DepthFailOp = StencilOperation.Zero,
                        PassOp = StencilOperation.Zero,
                    };
                }

                state.StencilBack = state.StencilFront;
                break;

            case StencilRole.ClipApply:
                // The comparison is against the winding bits, where the clip reference reads as
                // zero, so this passes wherever the winding is non zero. Replacing with that
                // reference sets the mask and clears the winding at once; failing zeroes any stray
                // bits.
                state.StencilEnabled = true;
                state.StencilReadMask = WindingMask;
                state.StencilWriteMask = 0xFF;
                state.StencilFront = new StencilFaceState
                {
                    Compare = CompareFunction.NotEqual,
                    FailOp = StencilOperation.Zero,
                    DepthFailOp = StencilOperation.Zero,
                    PassOp = StencilOperation.Replace,
                };

                state.StencilBack = state.StencilFront;
                break;

            case StencilRole.ClipClear:
                state.StencilEnabled = true;
                state.StencilReadMask = 0xFF;
                state.StencilWriteMask = 0xFF;
                state.StencilFront = new StencilFaceState
                {
                    Compare = CompareFunction.Always,
                    FailOp = StencilOperation.Keep,
                    DepthFailOp = StencilOperation.Keep,
                    PassOp = StencilOperation.Replace,
                };

                state.StencilBack = state.StencilFront;
                break;

            case StencilRole.None:
            default:
                if (clipped)
                {
                    // An ordinary colour draw confined to the mask: a READ ONLY test, so the draw
                    // cannot disturb the mask it is testing against.
                    state.StencilEnabled = true;
                    state.StencilReadMask = ClipBit;
                    state.StencilWriteMask = 0;
                    state.StencilFront = new StencilFaceState
                    {
                        Compare = CompareFunction.Equal,
                        FailOp = StencilOperation.Keep,
                        DepthFailOp = StencilOperation.Keep,
                        PassOp = StencilOperation.Keep,
                    };

                    state.StencilBack = state.StencilFront;
                }

                break;
        }

        return state;
    }

    // === device resources ===

    private Result CreateSamplers()
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc desc = new SamplerDesc
        {
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
        };

        if (!m_device.CreateSampler(desc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        // The spread samplers: a gradient ramp wraps or mirrors, so the shader's raw parameter
        // tiles per pixel rather than being clamped per vertex.
        desc.AddressU = AddressMode.Repeat;
        desc.AddressV = AddressMode.Repeat;
        desc.AddressW = AddressMode.Repeat;
        if (!m_device.CreateSampler(desc).TryGetValue(out m_samplerRepeat))
        {
            return ErrorCode.Unknown;
        }

        desc.AddressU = AddressMode.MirrorRepeat;
        desc.AddressV = AddressMode.MirrorRepeat;
        desc.AddressW = AddressMode.MirrorRepeat;
        if (!m_device.CreateSampler(desc).TryGetValue(out m_samplerMirror))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private SamplerHandle SamplerForSpread(VGGradientSpread spread) => spread switch
    {
        VGGradientSpread.Repeat => m_samplerRepeat,
        VGGradientSpread.Reflect => m_samplerMirror,
        VGGradientSpread.Pad => m_sampler,
        _ => throw new ArgumentOutOfRangeException(nameof(spread), spread,
            "no sampler is named for this gradient spread"),
    };

    private Result CreateLayouts()
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex | ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        // ONE uniform buffer shared across slices, addressed by a dynamic offset. Without this
        // every surface would need its own buffer and its own bind group.
        entries[0].HasDynamicOffset = true;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_bindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_bindGroupLayout];
        PipelineLayoutDesc pipelineDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private Result CreateUnifiedLayout()
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex | ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(2, ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, ShaderStage.Fragment),
            BindGroupLayoutEntry.StorageBuffer(4, ShaderStage.Fragment, readOnly: true,
                stride: RecordSize),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        // By slice and layer, as CreateLayouts has it.
        entries[0].HasDynamicOffset = true;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_unifiedBindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_unifiedBindGroupLayout];
        PipelineLayoutDesc pipelineDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineDesc).TryGetValue(out m_unifiedPipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private Result CreatePerFrameResources()
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        Resize(m_vertexBuffers, m_frameCount);
        Resize(m_indexBuffers, m_frameCount);
        Resize(m_uniformBuffers, m_frameCount);
        Resize(m_frameVertexCapacity, m_frameCount);

        for (int i = 0; i < m_frameCount; i++)
        {
            if (!CreateGeometryBuffers(out BufferHandle vertexBuffer,
                out BufferHandle indexBuffer))
            {
                return ErrorCode.Unknown;
            }

            m_vertexBuffers[i] = vertexBuffer;
            m_indexBuffers[i] = indexBuffer;
            m_frameVertexCapacity[i] = m_targetVertexCapacity;

            BufferDesc uniformDesc = new BufferDesc
            {
                Size = (ulong)MaxUniformSlots * UniformSlotSize,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            if (!m_device.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
            {
                return ErrorCode.Unknown;
            }

            m_uniformBuffers[i] = uniformBuffer;
        }

        if (!m_unifiedPipeline.IsValid)
        {
            return Result.Ok;
        }

        Resize(m_recordBuffers, m_frameCount);
        Resize(m_frameRecordCapacity, m_frameCount);
        for (int i = 0; i < m_frameCount; i++)
        {
            if (!CreateRecordBuffer(out BufferHandle recordBuffer))
            {
                return ErrorCode.Unknown;
            }

            m_recordBuffers[i] = recordBuffer;
            m_frameRecordCapacity[i] = m_targetRecordCapacity;
        }

        return Result.Ok;
    }

    private bool CreateRecordBuffer(out BufferHandle buffer)
    {
        buffer = BufferHandle.Invalid;
        BufferDesc desc = new BufferDesc
        {
            Size = (ulong)m_targetRecordCapacity * RecordSize,
            Usage = BufferUsage.StorageRead,
            Memory = MemoryLocation.CpuToGpu,
        };

        return (m_device != null) && m_device.CreateBuffer(desc).TryGetValue(out buffer);
    }

    /// Whether the slice's records fit, ending at `end`. When they do not, the target capacity is
    /// raised and the slice skipped, as FitsOrGrows does.
    private bool RecordsFitOrGrow(int frameIndex, uint end)
    {
        if (!m_unifiedPipeline.IsValid || (end <= m_frameRecordCapacity[frameIndex]))
        {
            return true;
        }

        while (m_targetRecordCapacity < end)
        {
            m_targetRecordCapacity *= 2;
        }

        return false;
    }

    /// GrowFrameBuffers for the slot's records, which bind groups name, so those go as well.
    private void GrowFrameRecords(int frameIndex)
    {
        if ((m_device == null) || !m_unifiedPipeline.IsValid
            || (m_frameRecordCapacity[frameIndex] >= m_targetRecordCapacity)
            || !CreateRecordBuffer(out BufferHandle grown))
        {
            return;
        }

        foreach ((UnifiedGroupKey key, UnifiedGroup group) in m_unifiedGroups)
        {
            if (key.Frame == frameIndex)
            {
                DestroyUnifiedGroup(key, group);
            }
        }

        BufferHandle doomed = m_recordBuffers[frameIndex];
        if (doomed.IsValid)
        {
            m_device.DestroyBuffer(ref doomed);
        }

        m_recordBuffers[frameIndex] = grown;
        m_frameRecordCapacity[frameIndex] = m_targetRecordCapacity;
        m_frameUploads[frameIndex].Clear();
    }

    // === the unified pipeline's bind groups ===

    /// The group for a draw's textures, built on first use. An unused slot, or a texture with no
    /// view, takes the batch's white one, since every slot of a layout must be bound.
    private BindGroupHandle GetUnifiedGroup(UnifiedTextures textures, int frameIndex, int white)
    {
        TextureViewHandle fallback = ViewFor(white);
        if ((m_device == null) || !fallback.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        TextureViewHandle Slot(int texture)
        {
            TextureViewHandle view = (texture < 0) ? fallback : ViewFor(texture);
            return view.IsValid ? view : fallback;
        }

        UnifiedGroupKey key = new UnifiedGroupKey(frameIndex, Slot(textures.Slot0),
            Slot(textures.Slot1), Slot(textures.Slot2), Slot(textures.Slot3));
        ref UnifiedGroup held = ref CollectionsMarshal.GetValueRefOrNullRef(m_unifiedGroups, key);
        if (!Unsafe.IsNullRef(ref held))
        {
            held.LastUsed = m_unifiedPrepares;
            return held.Group;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_uniformBuffers[frameIndex], 0,
                (ulong)Marshal.SizeOf<VGUniforms>()),
            BindGroupEntry.TextureEntry(key.Slot0),
            BindGroupEntry.TextureEntry(key.Slot1),
            BindGroupEntry.TextureEntry(key.Slot2),
            BindGroupEntry.TextureEntry(key.Slot3),
            BindGroupEntry.BufferEntry(m_recordBuffers[frameIndex], 0,
                (ulong)m_frameRecordCapacity[frameIndex] * RecordSize),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_unifiedBindGroupLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle group))
        {
            return BindGroupHandle.Invalid;
        }

        m_unifiedGroups.Add(key, new UnifiedGroup { Group = group, LastUsed = m_unifiedPrepares });
        return group;
    }

    private TextureViewHandle ViewFor(int texture) => (texture < m_batchTextures.Count)
        ? (GetOrCreateCachedTexture(m_batchTextures[texture])?.View ?? TextureViewHandle.Invalid)
        : TextureViewHandle.Invalid;

    /// Drops the groups that name `view`, which is going or is now another image's.
    private void ForgetUnifiedGroups(TextureViewHandle view)
    {
        // Removing while enumerating is allowed: it does not invalidate a dictionary's enumerator.
        foreach ((UnifiedGroupKey key, UnifiedGroup group) in m_unifiedGroups)
        {
            if ((key.Slot0 == view) || (key.Slot1 == view) || (key.Slot2 == view)
                || (key.Slot3 == view))
            {
                DestroyUnifiedGroup(key, group);
            }
        }
    }

    private void DestroyUnifiedGroups()
    {
        foreach ((UnifiedGroupKey key, UnifiedGroup group) in m_unifiedGroups)
        {
            DestroyUnifiedGroup(key, group);
        }
    }

    private void DestroyUnifiedGroup(UnifiedGroupKey key, UnifiedGroup group)
    {
        BindGroupHandle handle = group.Group;
        m_device?.DestroyBindGroup(ref handle);
        m_unifiedGroups.Remove(key);
    }

    /// Lets go of the rebuilt batches and the texture sets nothing has drawn in a while.
    private void ReleaseIdleUnified()
    {
        for (int i = m_unifiedBatches.Count - 1; i >= 0; i--)
        {
            if ((m_unifiedPrepares - m_unifiedBatches[i].LastUsed) > UnifiedIdlePrepares)
            {
                m_unifiedBatches.RemoveAt(i);
            }
        }

        foreach ((UnifiedGroupKey key, UnifiedGroup group) in m_unifiedGroups)
        {
            if ((m_unifiedPrepares - group.LastUsed) > UnifiedIdlePrepares)
            {
                DestroyUnifiedGroup(key, group);
            }
        }
    }

    private bool CreateGeometryBuffers(out BufferHandle outVertexBuffer,
        out BufferHandle outIndexBuffer)
    {
        outVertexBuffer = BufferHandle.Invalid;
        outIndexBuffer = BufferHandle.Invalid;

        if (m_device == null)
        {
            return false;
        }

        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)m_targetVertexCapacity * VGRenderVertex.SizeInBytes,
            Usage = BufferUsage.Vertex,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!m_device.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return false;
        }

        BufferDesc indexDesc = new BufferDesc
        {
            Size = (ulong)m_targetVertexCapacity * 3 * sizeof(uint),
            Usage = BufferUsage.Index,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!m_device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            BufferHandle doomed = vertexBuffer;
            m_device.DestroyBuffer(ref doomed);
            return false;
        }

        outVertexBuffer = vertexBuffer;
        outIndexBuffer = indexBuffer;
        return true;
    }

    /// Recreates one frame slot's geometry buffers at the current target capacity.
    ///
    /// Called from BeginFrame, where the slot's previous submission has been awaited. The buffers
    /// are bound directly rather than through a bind group, so there are no descriptors to fix up.
    private void GrowFrameBuffers(int frameIndex)
    {
        if ((m_device == null) || (m_frameVertexCapacity[frameIndex] >= m_targetVertexCapacity))
        {
            return;
        }

        if (!CreateGeometryBuffers(out BufferHandle vertexBuffer, out BufferHandle indexBuffer))
        {
            return;
        }

        if (m_vertexBuffers[frameIndex].IsValid)
        {
            BufferHandle doomed = m_vertexBuffers[frameIndex];
            m_device.DestroyBuffer(ref doomed);
        }

        if (m_indexBuffers[frameIndex].IsValid)
        {
            BufferHandle doomed = m_indexBuffers[frameIndex];
            m_device.DestroyBuffer(ref doomed);
        }

        m_vertexBuffers[frameIndex] = vertexBuffer;
        m_indexBuffers[frameIndex] = indexBuffer;
        m_frameVertexCapacity[frameIndex] = m_targetVertexCapacity;

        // New buffers hold nothing.
        m_frameUploads[frameIndex].Clear();
    }

    /// One value into a mapped buffer, which is how every uniform block is written.
    private void WriteValue<T>(BufferHandle buffer, ulong offset, T value)
        where T : unmanaged
    {
        ReadOnlySpan<T> one = new ReadOnlySpan<T>(in value);
        WriteBuffer(buffer, offset, one);
    }

    /// A span of values into a mapped buffer.
    ///
    /// Typed, where the Beef took a void pointer and a byte count: the element type is what the
    /// size comes from, so a caller cannot pass a length that does not match its data.
    /// False when it could not be written; nothing to write is written.
    private unsafe bool WriteBuffer<T>(BufferHandle buffer, ulong offset, ReadOnlySpan<T> data)
        where T : unmanaged
    {
        if (data.IsEmpty)
        {
            return true;
        }

        if ((m_device == null) || !buffer.IsValid)
        {
            return false;
        }

        void* mapped = m_device.Map(buffer);
        if (mapped == null)
        {
            return false;
        }

        ReadOnlySpan<byte> source = MemoryMarshal.AsBytes(data);
        Span<byte> destination = new Span<byte>((byte*)mapped + offset, source.Length);
        source.CopyTo(destination);
        m_device.Unmap(buffer);
        return true;
    }

    /// The batch's vertices into a mapped buffer, copied as they are: a VGVertex and a
    /// VGRenderVertex have the same layout. `layers` are the batch's own, prepared.
    private unsafe bool WriteVertices(VGBatch batch, BufferHandle buffer, ulong offset,
        ReadOnlySpan<PreparedLayer> layers)
    {
        ReadOnlySpan<VGVertex> source = CollectionsMarshal.AsSpan(batch.Vertices);
        if (source.IsEmpty)
        {
            return true;
        }

        if ((m_device == null) || !buffer.IsValid)
        {
            return false;
        }

        void* mapped = m_device.Map(buffer);
        if (mapped == null)
        {
            return false;
        }

        Span<VGRenderVertex> vertices =
            new Span<VGRenderVertex>((byte*)mapped + offset, source.Length);
        MemoryMarshal.Cast<VGVertex, VGRenderVertex>(source).CopyTo(vertices);

        // A composite samples its layer's target where its geometry lies: texcoords from
        // positions, over the target's bucketed size.
        foreach (VGCommand command in batch.Commands)
        {
            if ((command.DrawMode != VGDrawMode.Layer) || (command.CompositeLayer < 0))
            {
                continue;
            }

            PreparedLayer layer = layers[command.CompositeLayer];
            if (!layer.Valid)
            {
                continue; // the composite is skipped at Render
            }

            for (int k = 0; k < command.IndexCount; k++)
            {
                int at = (int)batch.Indices[command.StartIndex + k];
                if (at >= source.Length)
                {
                    continue;
                }

                // Read from the batch, never from the mapping, which may be write combined.
                Float2 position = source[at].Position;
                vertices[at].TexCoord = new Float2(
                    (position.X - layer.Bounds.X) / layer.TargetWidth,
                    (position.Y - layer.Bounds.Y) / layer.TargetHeight);
            }
        }

        m_device.Unmap(buffer);
        return true;
    }

    /// The projection of a layer: device content from (x, y) over width by height onto its target.
    private static Float4x4 OrthoOffCenter(float x, float y, float width, float height)
    {
        Float4x4 m = OrthoOffCenter(width, height);
        m[3, 0] = -1.0f - (2.0f * x / width);
        m[3, 1] = 1.0f + (2.0f * y / height);
        return m;
    }

    /// An off centre orthographic projection with Y DOWN, which is what screen coordinates are:
    /// the origin is the top left corner and Y grows downward.
    private static Float4x4 OrthoOffCenter(float width, float height)
    {
        Float4x4 m = Float4x4.Identity();
        m[0, 0] = 2.0f / width;
        m[1, 1] = -2.0f / height;
        m[2, 2] = -0.5f;
        m[3, 0] = -1.0f;
        m[3, 1] = 1.0f;
        m[3, 2] = 0.5f;
        return m;
    }

    private static uint RoundUpToBucket(uint size)
        => (size + LayerTargetBucket - 1) / LayerTargetBucket * LayerTargetBucket;

    /// Blurs a drawn layer's target into `intoIndex`, itself or a copy: across into a scratch
    /// target, then down, both single sampled since the content is resolved already. False, with
    /// nothing done, without a scratch target. Leaves both ends in ShaderRead.
    private bool BlurLayer(ICommandEncoder encoder, int frameIndex, PreparedLayer layer,
        int targetIndex, int intoIndex)
    {
        int scratchIndex = AcquireLayerTarget(frameIndex, layer.TargetWidth, layer.TargetHeight,
            true);
        if (scratchIndex < 0)
        {
            return false;
        }

        LayerTarget target = m_layerTargets[targetIndex];
        LayerTarget scratch = m_layerTargets[scratchIndex];
        LayerTarget into = m_layerTargets[intoIndex];

        encoder.TransitionTexture(scratch.Color, ResourceState.Undefined,
            ResourceState.RenderTarget);
        BlurPass(encoder, layer, target, scratch, layer.BlurUniformOffset);
        encoder.TransitionTexture(scratch.Color, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
        encoder.TransitionTexture(into.Color,
            (intoIndex == targetIndex) ? ResourceState.ShaderRead : ResourceState.Undefined,
            ResourceState.RenderTarget);
        BlurPass(encoder, layer, scratch, into, layer.BlurUniformOffset + UniformSlotSize);
        encoder.TransitionTexture(into.Color, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
        return true;
    }

    /// One axis of a layer's blur, `from` sampled into `into`.
    private void BlurPass(ICommandEncoder encoder, PreparedLayer layer, LayerTarget from,
        LayerTarget into, uint uniformOffset)
    {
        ColorAttachment color = new ColorAttachment
        {
            View = into.ColorView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.0f, 0.0f, 0.0f, 0.0f),
        };

        RenderPassDesc desc = new RenderPassDesc();
        desc.ColorAttachments.Add(color);
        desc.Label = "VG layer blur";

        IRenderPassEncoder? pass = encoder.BeginRenderPass(desc);
        if (pass == null)
        {
            return;
        }

        pass.SetViewport(0.0f, 0.0f, layer.Width, layer.Height, 0.0f, 1.0f);
        pass.SetScissor(0, 0, layer.Width, layer.Height);
        pass.SetPipeline(m_blurPipeline);
        Span<uint> dynamicOffsets = [uniformOffset];
        pass.SetBindGroup(0, from.BindGroup, dynamicOffsets);
        pass.Draw(3, 1, 0, 0);
        pass.End();
        m_lastLayerStats.Drawn++;
    }

    /// The blur pipeline: no vertex buffer (one triangle from the vertex index), single sampled, no
    /// stencil, writing what it computes, since the target holds only the layer.
    private Result<RenderPipelineHandle> CreateBlurPipeline(ShaderModuleHandle vertexShader,
        ShaderModuleHandle fragmentShader)
    {
        if (m_device == null)
        {
            return ErrorCode.Unknown;
        }

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = m_targetFormat,
        };

        ColorTargetState[] colorTargets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
        };

        desc.Vertex.Shader = new ProgrammableStage(vertexShader, ShaderStage.Vertex);
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(fragmentShader, ShaderStage.Fragment),
            Targets = colorTargets,
        };

        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;
        desc.Multisample.Count = 1;

        if (m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return pipeline;
        }

        return ErrorCode.Unknown;
    }

    /// A free target of the size in the frame slot's pool, or a new one; -1 when the device cannot
    /// make it. `plain`: colour alone (a blur's scratch), else the renderer's sample count and
    /// stencil too.
    private int AcquireLayerTarget(int frameIndex, uint width, uint height, bool plain)
    {
        if (m_device == null)
        {
            return -1;
        }

        for (int i = 0; i < m_layerTargets.Count; i++)
        {
            LayerTarget existing = m_layerTargets[i];
            if ((existing.Frame == frameIndex) && !existing.InUse && (existing.Width == width)
                && (existing.Height == height) && (existing.Plain == plain))
            {
                existing.InUse = true;
                return i;
            }
        }

        LayerTarget target = new LayerTarget
        {
            Frame = frameIndex,
            Width = width,
            Height = height,
            InUse = true,
            Plain = plain,
        };

        bool made = m_device
                .CreateTexture(TextureDesc.RenderTarget(m_targetFormat, width, height, 1,
                    "VG layer"))
                .TryGetValue(out target.Color)
            && m_device.CreateTextureView(target.Color, new TextureViewDesc())
                .TryGetValue(out target.ColorView);

        if (made && !plain && (m_targetConfig.SampleCount > 1))
        {
            TextureDesc msaaDesc = TextureDesc.RenderTarget(m_targetFormat, width, height,
                m_targetConfig.SampleCount, "VG layer MSAA");
            msaaDesc.Usage = TextureUsage.RenderTarget;
            made = m_device.CreateTexture(msaaDesc).TryGetValue(out target.Msaa)
                && m_device.CreateTextureView(target.Msaa, new TextureViewDesc())
                    .TryGetValue(out target.MsaaView);
        }

        if (made && !plain && (m_targetConfig.DepthStencilFormat != TextureFormat.Undefined))
        {
            TextureDesc depthDesc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = m_targetConfig.DepthStencilFormat,
                Width = width,
                Height = height,
                Depth = 1,
                Usage = TextureUsage.DepthStencil,
                SampleCount = m_targetConfig.SampleCount,
                Label = "VG layer stencil",
            };

            made = m_device.CreateTexture(depthDesc).TryGetValue(out target.DepthStencil)
                && m_device.CreateTextureView(target.DepthStencil, new TextureViewDesc())
                    .TryGetValue(out target.DepthStencilView);
        }

        if (made)
        {
            // The frame's uniforms, the target, and the clamp sampler.
            BindGroupEntry[] entries =
            [
                BindGroupEntry.BufferEntry(m_uniformBuffers[frameIndex], 0,
                    (ulong)Marshal.SizeOf<VGUniforms>()),
                BindGroupEntry.TextureEntry(target.ColorView),
                BindGroupEntry.SamplerEntry(m_sampler),
            ];

            BindGroupDesc desc = new BindGroupDesc
            {
                Layout = m_bindGroupLayout,
                Entries = entries,
            };

            made = m_device.CreateBindGroup(desc).TryGetValue(out target.BindGroup);
        }

        if (!made)
        {
            DisposeLayerTarget(target);
            return -1;
        }

        m_layerTargets.Add(target);
        return m_layerTargets.Count - 1;
    }

    /// The frame slot's work is done: its targets are free again, and those unused for a while are
    /// freed.
    private void ReleaseLayerTargets(int frameIndex)
    {
        for (int i = m_layerTargets.Count - 1; i >= 0; i--)
        {
            LayerTarget target = m_layerTargets[i];
            if (target.Frame != frameIndex)
            {
                continue;
            }

            if (target.InUse)
            {
                target.InUse = false;
                target.IdleFrames = 0;
            }
            else if (++target.IdleFrames > LayerTargetIdleFrames)
            {
                DisposeLayerTarget(target);
                m_layerTargets.RemoveAt(i);
            }
        }
    }

    private void DisposeLayerTarget(LayerTarget target)
    {
        if (m_device == null)
        {
            return;
        }

        if (target.BindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref target.BindGroup);
        }

        if (target.DepthStencilView.IsValid)
        {
            m_device.DestroyTextureView(ref target.DepthStencilView);
        }

        if (target.DepthStencil.IsValid)
        {
            m_device.DestroyTexture(ref target.DepthStencil);
        }

        if (target.MsaaView.IsValid)
        {
            m_device.DestroyTextureView(ref target.MsaaView);
        }

        if (target.Msaa.IsValid)
        {
            m_device.DestroyTexture(ref target.Msaa);
        }

        if (target.ColorView.IsValid)
        {
            m_device.DestroyTextureView(ref target.ColorView);
        }

        if (target.Color.IsValid)
        {
            m_device.DestroyTexture(ref target.Color);
        }
    }

    private void DestroyPipeline(ref RenderPipelineHandle pipeline)
    {
        if ((m_device != null) && pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref pipeline);
        }

        pipeline = RenderPipelineHandle.Invalid;
    }

    private void DestroyBuffers(List<BufferHandle> buffers)
    {
        if (m_device != null)
        {
            for (int i = 0; i < buffers.Count; i++)
            {
                if (!buffers[i].IsValid)
                {
                    continue;
                }

                BufferHandle buffer = buffers[i];
                m_device.DestroyBuffer(ref buffer);
            }
        }

        buffers.Clear();
    }

    /// Beef's `List.Resize`, which C# has no counterpart for: a list of `count` default elements,
    /// which the per frame tables are then indexed into.
    private static void Resize<T>(List<T> list, int count)
    {
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < count)
        {
            list.Add(default!);
        }
    }

    /// A layer as Prepare placed it: kept within its parent, with its projection's uniform slot.
    private struct PreparedLayer
    {
        public int Parent = -1;

        /// Device bounds, on whole pixels.
        public Rectangle Bounds = default;

        /// The content's size.
        public uint Width = 0;
        public uint Height = 0;

        /// The target's, bucketed.
        public uint TargetWidth = 0;
        public uint TargetHeight = 0;
        public uint UniformOffset = 0;

        /// The sigma, 0 for none or no blur pipeline.
        public float Blur = 0.0f;

        /// A blurred copy's sigma, for backdrop composites.
        public float BackdropBlur = 0.0f;

        /// Its two passes' slots, across then down.
        public uint BlurUniformOffset = 0;

        /// Ancestors: parents draw after their children.
        public int Depth = 0;

        /// Into m_layerTargets, set by RenderLayers.
        public int Target = -1;

        /// The blurred copy, set by RenderLayers.
        public int BackdropTarget = -1;
        public bool Valid = false;

        public PreparedLayer()
        {
        }
    }

    /// An offscreen target layers draw into, owned by one frame slot and reused once that slot's
    /// frame has finished on the GPU.
    private sealed class LayerTarget
    {
        /// Single sampled, and what the composite samples.
        public TextureHandle Color;
        public TextureViewHandle ColorView;

        /// When the renderer draws multisampled, resolved into Color.
        public TextureHandle Msaa;
        public TextureViewHandle MsaaView;

        /// When the renderer's pipelines carry one.
        public TextureHandle DepthStencil;
        public TextureViewHandle DepthStencilView;
        public BindGroupHandle BindGroup;
        public uint Width;
        public uint Height;
        public int Frame;
        public int IdleFrames;
        public bool InUse;

        /// Colour alone: a blur's scratch.
        public bool Plain;
    }
}
