using System;
using CImGui;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;
using static CImGui.CImGuiNative;

namespace Imgui;

/// A Dear ImGui renderer on the engine's own RHI, rather than one of the stock backends.
///
/// It owns the pipeline, the font atlas and the per frame geometry. Prepare readies a frame's
/// draw data before a pass and Draw records it into one (the render subsystem's shared overlay
/// pass, the window turned onto the target when the swapchain is pre-rotated); Render does both
/// in a pass of its own that LOADS what is already there. The interface is drawn over the scene,
/// never instead of it.
internal sealed unsafe class ImguiRenderer : IDisposable
{
    /// The most frames the engine ever has in flight, which bounds the slot table.
    private const int MaxFramesInFlight = 4;

    /// The web startup re-record window; see UploadTexture.
    private const uint FontUploadFrames = 20;

    private readonly ImguiFrameSlot[] m_frames = new ImguiFrameSlot[MaxFramesInFlight];

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight;

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private TextureFormat m_pipelineFormat = TextureFormat.Undefined;
    private TextureFormat m_pipelineDepthStencil = TextureFormat.Undefined;

    private TextureHandle m_fontTexture = TextureHandle.Invalid;
    private TextureViewHandle m_fontView = TextureViewHandle.Invalid;
    private BufferHandle m_fontStaging = BufferHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private uint m_fontWidth;
    private uint m_fontHeight;
    private bool m_fontDirty = true;
    private uint m_fontUploadFrames;

    /// What Prepare readied for the next Draw, one of m_frames.
    private ImguiFrameSlot? m_prepared;

    private bool m_disposed;

    public ImguiRenderer(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(shaders);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = System.Math.Clamp(framesInFlight, 1u, MaxFramesInFlight);
        for (int i = 0; i < m_frames.Length; i++)
        {
            m_frames[i] = new ImguiFrameSlot();
        }
    }

    /// The projection, the font and the sampler are ONE set: everything the interface draws
    /// uses the same atlas, so there is nothing to rebind between draws but the scissor.
    public Result Initialize()
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, Diligent.RHI.ShaderStage.Vertex),
            BindGroupLayoutEntry.SampledTexture(0, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, Diligent.RHI.ShaderStage.Fragment),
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
            Label = "imgui.sampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        // The projection is per SLOT rather than shared: a frame still in flight would
        // otherwise have its matrix overwritten by the one being recorded.
        for (uint i = 0; i < m_framesInFlight; i++)
        {
            BufferDesc projectionDesc = new BufferDesc
            {
                Size = (ulong)sizeof(Float4x4),
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
                Label = "imgui.proj",
            };

            if (!m_device.CreateBuffer(projectionDesc).TryGetValue(out BufferHandle projection))
            {
                return ErrorCode.Unknown;
            }

            m_frames[i].Projection = projection;
        }

        // The bindings wait for the ATLAS, which the library hands over as a request on a later
        // frame rather than at startup.
        return Result.Ok;
    }

    /// The projection a vertex in window pixels takes to clip space on a target of `target`
    /// pixels that the window is drawn into turned (`windowToTarget`: the overlay view's
    /// WindowToTargetTransform, the identity when nothing is turned): the turn, then the
    /// target's orthographic map (0..width, 0..height, Y down). Row vectors.
    public static Float4x4 Projection(Float2 target, Float4x4 windowToTarget)
    {
        Float4x4 ortho = default;
        ortho[0, 0] = 2.0f / target.X;
        ortho[1, 1] = -2.0f / target.Y;
        ortho[2, 2] = 1.0f;
        ortho[3, 3] = 1.0f;
        ortho[3, 0] = -1.0f;
        ortho[3, 1] = 1.0f;
        return windowToTarget * ortho;
    }

    /// The scissor for a draw's clip rectangle, in window pixels, on the target: turned with the
    /// window (`turn`, the window `window` pixels) and kept inside the target, since a scissor
    /// outside the attachment drops the whole command buffer on a validating backend. False when
    /// nothing of it is left.
    public static bool Scissor(Rectangle clip, ContentRotation turn, Float2 window,
        uint targetWidth, uint targetHeight, out uint x, out uint y, out uint width,
        out uint height)
    {
        x = 0;
        y = 0;
        width = 0;
        height = 0;

        Rectangle r = ContentFit.TurnRectangle(clip, turn, window);
        float x0 = MathF.Max(r.X, 0.0f);
        float y0 = MathF.Max(r.Y, 0.0f);
        float x1 = MathF.Min(r.X + r.Width, targetWidth);
        float y1 = MathF.Min(r.Y + r.Height, targetHeight);
        if ((x1 <= x0) || (y1 <= y0))
        {
            return false;
        }

        x = (uint)x0;
        y = (uint)y0;
        width = (uint)x1 - x;
        height = (uint)y1 - y;
        return (width > 0) && (height > 0);
    }

    /// Readies `drawData` for a pass on a target of `targetFormat` (with `depthStencilFormat`'s
    /// attachment, Undefined for none) and `target` pixels: the font, the geometry and the
    /// projection, recorded on `encoder` BEFORE the pass opens, because a copy cannot be
    /// recorded inside one. False when there is nothing to draw; Draw then draws nothing.
    public bool Prepare(ICommandEncoder encoder, TextureFormat targetFormat,
        TextureFormat depthStencilFormat, Float2 target, Float4x4 windowToTarget,
        ImDrawData* drawData, uint frameIndex)
    {
        m_prepared = null;
        if (drawData == null)
        {
            return false;
        }

        ServiceTextures(encoder, drawData);
        RenderPipelineHandle pipeline = EnsurePipeline(targetFormat, depthStencilFormat);
        if (!pipeline.IsValid)
        {
            return false;
        }

        if ((drawData->TotalVtxCount <= 0) || (drawData->CmdListsCount <= 0))
        {
            return false;
        }

        ImguiFrameSlot slot = m_frames[frameIndex % m_framesInFlight];
        if (!slot.Bindings.IsValid)
        {
            // No atlas yet, so there is nothing the draws could sample.
            return false;
        }

        if (UploadGeometry(slot, drawData).IsError)
        {
            return false;
        }

        Float4x4 projection = Projection(target, windowToTarget);
        void* mappedProjection = m_device.Map(slot.Projection);
        if (mappedProjection != null)
        {
            *(Float4x4*)mappedProjection = projection;
            m_device.Unmap(slot.Projection);
        }

        m_prepared = slot;
        return true;
    }

    /// Draws what Prepare readied into the open `pass` on a `targetWidth` x `targetHeight`
    /// target, the window (`window` pixels) drawn into it turned by `turn`.
    public void Draw(IRenderPassEncoder pass, ImDrawData* drawData, ContentRotation turn,
        Float2 window, uint targetWidth, uint targetHeight)
    {
        ArgumentNullException.ThrowIfNull(pass);

        ImguiFrameSlot? slot = m_prepared;
        m_prepared = null;
        if ((slot == null) || (drawData == null))
        {
            return;
        }

        pass.SetViewport(0.0f, 0.0f, targetWidth, targetHeight);
        pass.SetPipeline(m_pipeline);
        pass.SetVertexBuffer(0, slot.Vertices, 0);
        pass.SetIndexBuffer(slot.Indices, IndexFormat.UInt16, 0);

        ImVec2 clipOffset = drawData->DisplayPos;
        uint globalVertex = 0;
        uint globalIndex = 0;
        for (int n = 0; n < drawData->CmdListsCount; n++)
        {
            ImDrawList* commandList = drawData->CmdLists.Data[n];
            for (int c = 0; c < commandList->CmdBuffer.Size; c++)
            {
                ImDrawCmd command = commandList->CmdBuffer.Data[c];
                if ((command.ElemCount == 0) || (command.UserCallback != null))
                {
                    continue;
                }

                Rectangle clip = new Rectangle(command.ClipRect.x - clipOffset.x,
                    command.ClipRect.y - clipOffset.y,
                    command.ClipRect.z - command.ClipRect.x,
                    command.ClipRect.w - command.ClipRect.y);
                if (!Scissor(clip, turn, window, targetWidth, targetHeight, out uint x,
                    out uint y, out uint w, out uint h))
                {
                    continue;
                }

                pass.SetScissor((int)x, (int)y, w, h);
                pass.SetBindGroup(0, slot.Bindings, default);
                pass.DrawIndexed(command.ElemCount, 1, command.IdxOffset + globalIndex,
                    (int)(command.VtxOffset + globalVertex), 0);
            }

            globalVertex += (uint)commandList->VtxBuffer.Size;
            globalIndex += (uint)commandList->IdxBuffer.Size;
        }
    }

    /// Records the built draw data in a render pass of its own on `target`, LOADED and drawn
    /// over the scene, for an application with no render subsystem whose overlays would draw it.
    public void Render(ICommandEncoder encoder, TextureViewHandle target,
        TextureFormat targetFormat, uint width, uint height, ImDrawData* drawData,
        uint frameIndex)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!target.IsValid || (width == 0) || (height == 0))
        {
            return;
        }

        // The projection spans the display size the interface laid out for, which trails the
        // target by a frame across a resize (it is set at NewFrame); the scissors keep to the
        // target.
        Float2 size = new Float2(width, height);
        Float2 display = ((drawData != null) && (drawData->DisplaySize.x > 0.0f)
            && (drawData->DisplaySize.y > 0.0f))
            ? new Float2(drawData->DisplaySize.x, drawData->DisplaySize.y)
            : size;
        if (!Prepare(encoder, targetFormat, TextureFormat.Undefined, display,
            Float4x4.Identity(), drawData, frameIndex))
        {
            return;
        }

        ColorAttachment attachment = new ColorAttachment
        {
            View = target,

            // OVER the scene, never instead of it.
            LoadOp = LoadOp.Load,
            StoreOp = StoreOp.Store,
        };

        RenderPassDesc passDesc = new RenderPassDesc
        {
            Label = "imgui",
        };

        passDesc.ColorAttachments.Add(attachment);

        IRenderPassEncoder? pass = encoder.BeginRenderPass(passDesc);
        if (pass == null)
        {
            m_prepared = null;
            return;
        }

        Draw(pass, drawData, ContentRotation.None, display, width, height);
        pass.End();
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        Shutdown();
    }

    /// Services the interface's TEXTURE REQUESTS, which is how this version of the library
    /// hands its font atlas over.
    ///
    /// The atlas is no longer a thing the renderer reaches in and reads at startup: the library
    /// asks for a texture when it has one ready, and asks again whenever it repacks. Answering
    /// the request is what makes a font appear at all.
    private void ServiceTextures(ICommandEncoder encoder, ImDrawData* drawData)
    {
        if (drawData->Textures == null)
        {
            return;
        }

        ImVector_ImTextureDataPtr* textures = drawData->Textures;
        for (int i = 0; i < textures->Size; i++)
        {
            ImTextureData* texture = textures->Data[i];
            if (texture == null)
            {
                continue;
            }

            if ((texture->Status != ImTextureStatus.ImTextureStatus_WantCreate)
                && (texture->Status != ImTextureStatus.ImTextureStatus_WantUpdates))
            {
                continue;
            }

            UploadTexture(encoder, texture);
        }
    }

    /// Creates the one atlas this renderer keeps, and uploads its pixels.
    ///
    /// ONE only: the samples bind a single font atlas, so a request for a second is answered
    /// with the same texture rather than growing a table nothing would index.
    private void UploadTexture(ICommandEncoder encoder, ImTextureData* texture)
    {
        if ((texture->Pixels == null) || (texture->Width <= 0) || (texture->Height <= 0))
        {
            return;
        }

        uint width = (uint)texture->Width;
        uint height = (uint)texture->Height;
        ulong bytes = (ulong)width * height * 4;

        if (!m_fontTexture.IsValid || (m_fontWidth != width) || (m_fontHeight != height))
        {
            DestroyFont();

            TextureDesc textureDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = width,
                Height = height,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
                Label = "imgui.font",
            };

            if (!m_device.CreateTexture(textureDesc).TryGetValue(out m_fontTexture))
            {
                return;
            }

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Dimension = TextureViewDimension.Texture2D,
            };

            if (!m_device.CreateTextureView(m_fontTexture, viewDesc).TryGetValue(out m_fontView))
            {
                return;
            }

            BufferDesc stagingDesc = new BufferDesc
            {
                Size = bytes,
                Usage = BufferUsage.CopySrc,
                Memory = MemoryLocation.CpuToGpu,
                Label = "imgui.fontStaging",
            };

            if (!m_device.CreateBuffer(stagingDesc).TryGetValue(out m_fontStaging))
            {
                return;
            }

            m_fontWidth = width;
            m_fontHeight = height;
            m_fontDirty = true;
        }

        void* mapped = m_device.Map(m_fontStaging);
        if (mapped == null)
        {
            return;
        }

        new ReadOnlySpan<byte>(texture->Pixels, (int)bytes)
            .CopyTo(new Span<byte>(mapped, (int)bytes));
        m_device.Unmap(m_fontStaging);

        // UNDEFINED on the first upload and readable afterwards: re-declaring a live texture as
        // undefined would let a driver discard what is already in it.
        encoder.TransitionTexture(m_fontTexture,
            m_fontDirty ? ResourceState.Undefined : ResourceState.ShaderRead,
            ResourceState.CopyDst);

        BufferTextureCopyRegion region = new BufferTextureCopyRegion
        {
            BufferOffset = 0,
            BytesPerRow = width * 4,
            RowsPerImage = height,
            TextureExtent = new Extent3D(width, height, 1),
        };

        encoder.CopyBufferToTexture(m_fontStaging, m_fontTexture, region);
        encoder.TransitionTexture(m_fontTexture, ResourceState.CopyDst, ResourceState.ShaderRead);
        m_fontDirty = false;

        // The identity only has to be NON ZERO: one atlas is bound for everything, so nothing
        // ever looks it up.
        ImTextureData_SetTexID(texture, 1);

        // Status OK is the LATCH: ImGui stops asking once it is set, so the copy above is
        // recorded exactly once. A web startup submit can still be dropped, and losing that one
        // shot copy while the latch says done leaves ImGui rendering an empty atlas forever.
        // Re-record the (tiny) copy for the first frames instead, which is the same startup
        // window the IBL env bake and the probe captures use.
        //
        // A RUN TIME check where the Beef had #if BF_PLATFORM_WASM, as the rest of the port
        // does: one build carries both paths.
        if (OperatingSystem.IsBrowser())
        {
            m_fontUploadFrames++;
            if (m_fontUploadFrames >= FontUploadFrames)
            {
                ImTextureData_SetStatus(texture, ImTextureStatus.ImTextureStatus_OK);
            }
        }
        else
        {
            ImTextureData_SetStatus(texture, ImTextureStatus.ImTextureStatus_OK);
        }

        RebuildBindings();
    }

    /// Rebinds the slots onto the atlas that now exists.
    private void RebuildBindings()
    {
        if (!m_fontView.IsValid || !m_sampler.IsValid)
        {
            return;
        }

        for (uint i = 0; i < m_framesInFlight; i++)
        {
            ImguiFrameSlot slot = m_frames[i];
            if (!slot.Projection.IsValid)
            {
                continue;
            }

            // The library asks for its texture on a frame, so this rebinds while the previous
            // frame's command buffer is still recorded against the old set: the device keeps it
            // until that has run.
            if (slot.Bindings.IsValid)
            {
                m_device.DestroyBindGroup(ref slot.Bindings);
            }

            BindGroupEntry[] bindings =
            [
                BindGroupEntry.BufferEntry(slot.Projection, 0, (ulong)sizeof(Float4x4)),
                BindGroupEntry.TextureEntry(m_fontView),
                BindGroupEntry.SamplerEntry(m_sampler),
            ];

            BindGroupDesc bindGroupDesc = new BindGroupDesc
            {
                Layout = m_layout,
                Entries = bindings,
            };

            if (m_device.CreateBindGroup(bindGroupDesc).TryGetValue(out BindGroupHandle group))
            {
                slot.Bindings = group;
            }
        }
    }

    private void DestroyFont()
    {
        if (m_fontStaging.IsValid)
        {
            m_device.DestroyBuffer(ref m_fontStaging);
        }

        if (m_fontView.IsValid)
        {
            m_device.DestroyTextureView(ref m_fontView);
        }

        if (m_fontTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_fontTexture);
        }
    }

    private Result UploadGeometry(ImguiFrameSlot slot, ImDrawData* drawData)
    {
        ulong vertexBytes = (ulong)drawData->TotalVtxCount * (ulong)sizeof(ImDrawVert);
        ulong indexBytes = (ulong)drawData->TotalIdxCount * sizeof(ushort);
        if ((vertexBytes == 0) || (indexBytes == 0))
        {
            return ErrorCode.Unknown;
        }

        if (EnsureBuffer(ref slot.Vertices, ref slot.VertexCapacity, vertexBytes,
            BufferUsage.Vertex).IsError)
        {
            return ErrorCode.Unknown;
        }

        if (EnsureBuffer(ref slot.Indices, ref slot.IndexCapacity, indexBytes,
            BufferUsage.Index).IsError)
        {
            return ErrorCode.Unknown;
        }

        byte* vertexDestination = (byte*)m_device.Map(slot.Vertices);
        byte* indexDestination = (byte*)m_device.Map(slot.Indices);
        if ((vertexDestination == null) || (indexDestination == null))
        {
            if (vertexDestination != null)
            {
                m_device.Unmap(slot.Vertices);
            }

            if (indexDestination != null)
            {
                m_device.Unmap(slot.Indices);
            }

            return ErrorCode.Unknown;
        }

        // The lists are CONCATENATED into one pair of buffers, which is why the draw calls
        // carry a running vertex and index offset.
        ulong vertexOffset = 0;
        ulong indexOffset = 0;
        for (int n = 0; n < drawData->CmdListsCount; n++)
        {
            ImDrawList* commandList = drawData->CmdLists.Data[n];
            int listVertexBytes = commandList->VtxBuffer.Size * sizeof(ImDrawVert);
            int listIndexBytes = commandList->IdxBuffer.Size * sizeof(ushort);

            new ReadOnlySpan<byte>(commandList->VtxBuffer.Data, listVertexBytes)
                .CopyTo(new Span<byte>(vertexDestination + vertexOffset, listVertexBytes));
            vertexOffset += (ulong)listVertexBytes;

            new ReadOnlySpan<byte>(commandList->IdxBuffer.Data, listIndexBytes)
                .CopyTo(new Span<byte>(indexDestination + indexOffset, listIndexBytes));
            indexOffset += (ulong)listIndexBytes;
        }

        m_device.Unmap(slot.Vertices);
        m_device.Unmap(slot.Indices);
        return Result.Ok;
    }

    /// Grows a slot's buffer, with HEADROOM and rounded up, so a panel opening does not
    /// reallocate every frame while it animates open.
    private Result EnsureBuffer(ref BufferHandle buffer, ref ulong capacity, ulong bytes,
        BufferUsage usage)
    {
        if (buffer.IsValid && (capacity >= bytes))
        {
            return Result.Ok;
        }

        if (buffer.IsValid)
        {
            m_device.DestroyBuffer(ref buffer);
        }

        ulong want = (bytes + (bytes / 2) + 0xFFFF) & ~(ulong)0xFFFF;
        BufferDesc desc = new BufferDesc
        {
            Size = want,
            Usage = usage,
            Memory = MemoryLocation.CpuToGpu,
            Label = "imgui.geom",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle created))
        {
            buffer = BufferHandle.Invalid;
            capacity = 0;
            return ErrorCode.Unknown;
        }

        buffer = created;
        capacity = want;
        return Result.Ok;
    }

    /// The pipeline follows the TARGET's format: a window whose swapchain came back in another
    /// format after a device loss gets a pipeline that matches it. `depthStencilFormat` is the
    /// pass's depth attachment (Undefined for none: a pass of its own), which the interface
    /// neither tests nor writes.
    private RenderPipelineHandle EnsurePipeline(TextureFormat format,
        TextureFormat depthStencilFormat)
    {
        if (m_pipeline.IsValid && (m_pipelineFormat == format)
            && (m_pipelineDepthStencil == depthStencilFormat))
        {
            return m_pipeline;
        }

        ShaderModuleHandle vertexShader = m_shaders.GetVariant("imgui",
            Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragmentShader = m_shaders.GetVariant("imgui",
            Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertexShader.IsValid || !fragmentShader.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        // The vertex is two floats of position, two of texture coordinate and a packed colour,
        // which is the layout the interface builds its lists in.
        VertexAttribute[] attributes =
        [
            new VertexAttribute(VertexFormat.Float32x2, 0, 0),
            new VertexAttribute(VertexFormat.Float32x2, 8, 1),
            new VertexAttribute(VertexFormat.Unorm8x4, 16, 2),
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = (uint)sizeof(ImDrawVert),
            StepMode = VertexStepMode.Vertex,
            Attributes = attributes,
        };

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = format,
            Blend = BlendState.AlphaBlend,
        };

        ColorTargetState[] targets = [colorTarget];
        VertexBufferLayout[] buffers = [vertexLayout];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Label = "imgui",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertexShader, "main",
            Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;

        FragmentState fragment = new FragmentState
        {
            Shader = new ProgrammableStage(fragmentShader, "main",
                Diligent.RHI.ShaderStage.Fragment),
            Targets = targets,
        };

        desc.Fragment = fragment;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;
        if (depthStencilFormat != TextureFormat.Undefined)
        {
            desc.DepthStencil = new DepthStencilState
            {
                Format = depthStencilFormat,
                DepthTestEnabled = false,
                DepthWriteEnabled = false,
                DepthCompare = CompareFunction.Always,
            };
        }

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out m_pipeline))
        {
            m_pipeline = RenderPipelineHandle.Invalid;
            return RenderPipelineHandle.Invalid;
        }

        m_pipelineFormat = format;
        m_pipelineDepthStencil = depthStencilFormat;
        return m_pipeline;
    }

    private void Shutdown()
    {
        foreach (ImguiFrameSlot slot in m_frames)
        {
            if (slot.Bindings.IsValid)
            {
                m_device.DestroyBindGroup(ref slot.Bindings);
            }

            if (slot.Projection.IsValid)
            {
                m_device.DestroyBuffer(ref slot.Projection);
            }

            if (slot.Vertices.IsValid)
            {
                m_device.DestroyBuffer(ref slot.Vertices);
            }

            if (slot.Indices.IsValid)
            {
                m_device.DestroyBuffer(ref slot.Indices);
            }
        }

        if (m_pipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        DestroyFont();

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }
}
