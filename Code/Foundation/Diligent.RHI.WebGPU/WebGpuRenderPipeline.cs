using System;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A render pipeline.
///
/// One honest narrowing: a wireframe fill has no WebGPU shape at all, polygon mode not being in
/// the API, so it is refused and a caller keeps its debug wireframe off this backend. Depth bias
/// rides the depth stencil state, which is where WebGPU puts it.
public sealed unsafe class WebGpuRenderPipeline : IRenderPipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public WebGpuTables? Tables;

    private WGPURenderPipeline* m_handle;
    private WebGpuPipelineLayout? m_layout;

    /// Snapshotted off the layout so a pass encoder can resolve it on SetPipeline.
    private PushConstantEmulation m_pushConstants = new PushConstantEmulation();

    public IPipelineLayout Layout => m_layout!;

    public WGPURenderPipeline* Handle => m_handle;

    public PushConstantEmulation PushConstants => m_pushConstants;

    public Result Initialize(WGPUDevice* device, RenderPipelineDesc desc)
    {
        m_layout = WebGpuTables.LookUp(Tables, desc.Layout);
        if ((m_layout == null) || !desc.Vertex.Shader.Module.IsValid)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (desc.Primitive.FillMode == FillMode.Wireframe)
        {
            // WebGPU has no polygon mode.
            return Result.Fail(ErrorCode.Unknown);
        }

        m_pushConstants = m_layout.EmulationInfo;

        WebGpuShaderModule? vertexModule = WebGpuTables.LookUp(Tables, desc.Vertex.Shader.Module);
        if (vertexModule == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        string? vertexEntry = desc.Vertex.Shader.ResolvedEntryPoint(vertexModule.EntryPoint);
        if (string.IsNullOrEmpty(vertexEntry))
        {
            // No entry point named by the stage or its module.
            return Result.Fail(ErrorCode.Unknown);
        }

        ReadOnlySpan<VertexBufferLayout> bufferLayouts = desc.Vertex.Buffers.Span;

        // ONE attribute array for every buffer, each buffer layout pointing at its own window
        // of it. Beef kept a list per buffer and took a pointer into each, which it had to
        // promise never to resize; a single array has one address to pin and no such promise
        // to keep, and C# cannot `fixed` a count of arrays it does not know anyway.
        int totalAttributes = 0;
        foreach (VertexBufferLayout bufferLayout in bufferLayouts)
        {
            totalAttributes += bufferLayout.Attributes.Length;
        }

        WGPUVertexAttribute[] attributes = new WGPUVertexAttribute[totalAttributes];
        WGPUVertexBufferLayout[] vertexBuffers =
            new WGPUVertexBufferLayout[bufferLayouts.Length];

        int targetCount = desc.Fragment.HasValue ? desc.Fragment.Value.Targets.Length : 0;
        WGPUColorTargetState[] targets = new WGPUColorTargetState[targetCount];

        // Sized up front and never grown, for the reason the Beef gives: each target points at
        // an element of this, so a reallocation partway through would leave the earlier
        // targets pointing at freed blend states.
        WGPUBlendState[] blends = new WGPUBlendState[targetCount];

        WebGpuShaderModule? fragmentModule = null;
        string? fragmentEntry = string.Empty;
        if (desc.Fragment.HasValue)
        {
            FragmentState fs = desc.Fragment.Value;
            fragmentModule = WebGpuTables.LookUp(Tables, fs.Shader.Module);
            if (fragmentModule == null)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            fragmentEntry = fs.Shader.ResolvedEntryPoint(fragmentModule.EntryPoint);
            if (string.IsNullOrEmpty(fragmentEntry))
            {
                return Result.Fail(ErrorCode.Unknown);
            }
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);
        using WebGpuStrings.Label vertexName = new WebGpuStrings.Label(vertexEntry);
        using WebGpuStrings.Label fragmentName = new WebGpuStrings.Label(fragmentEntry);

        // Everything WebGPU reads through a pointer is pinned for the whole create call, and
        // the pointers are written INSIDE the block so they are the pinned addresses.
        fixed (WGPUVertexAttribute* attributeFirst = attributes)
        fixed (WGPUVertexBufferLayout* bufferFirst = vertexBuffers)
        fixed (WGPUColorTargetState* targetFirst = targets)
        fixed (WGPUBlendState* blendFirst = blends)
        {
            WGPURenderPipelineDescriptor wgpu = new WGPURenderPipelineDescriptor
            {
                label = label.View,
                layout = m_layout.Handle,
            };

            // ---- the vertex stage and its buffers ----
            wgpu.vertex.module = vertexModule.Handle;
            wgpu.vertex.entryPoint = vertexName.View;

            int written = 0;
            for (int i = 0; i < bufferLayouts.Length; i++)
            {
                VertexBufferLayout bufferLayout = bufferLayouts[i];
                ReadOnlySpan<VertexAttribute> source = bufferLayout.Attributes.Span;
                int first = written;

                foreach (VertexAttribute attribute in source)
                {
                    attributes[written++] = new WGPUVertexAttribute
                    {
                        format = WebGpuConversions.ToWgpuVertexFormat(attribute.Format),
                        offset = attribute.Offset,
                        shaderLocation = attribute.ShaderLocation,
                    };
                }

                vertexBuffers[i] = new WGPUVertexBufferLayout
                {
                    stepMode = WebGpuConversions.ToWgpuVertexStepMode(bufferLayout.StepMode),
                    arrayStride = bufferLayout.Stride,
                    attributeCount = (nuint)source.Length,
                    attributes = (source.Length > 0) ? attributeFirst + first : null,
                };
            }

            wgpu.vertex.bufferCount = (nuint)vertexBuffers.Length;
            wgpu.vertex.buffers = bufferFirst;

            // ---- the primitive state ----
            wgpu.primitive.topology =
                WebGpuConversions.ToWgpuPrimitiveTopology(desc.Primitive.Topology);
            wgpu.primitive.frontFace =
                WebGpuConversions.ToWgpuFrontFace(desc.Primitive.FrontFace);
            wgpu.primitive.cullMode = WebGpuConversions.ToWgpuCullMode(desc.Primitive.CullMode);

            // A strip topology REQUIRES a strip index format and a list must leave it
            // undefined, which is the other way round from most state: setting it on a list is
            // the error, not omitting it on a strip. Uint32 is what the engine's index buffers
            // are.
            bool isStrip = (desc.Primitive.Topology == PrimitiveTopology.LineStrip)
                || (desc.Primitive.Topology == PrimitiveTopology.TriangleStrip);
            wgpu.primitive.stripIndexFormat = isStrip
                ? WGPUIndexFormat.WGPUIndexFormat_Uint32
                : WGPUIndexFormat.WGPUIndexFormat_Undefined;

            wgpu.primitive.unclippedDepth = desc.Primitive.DepthClipEnabled ? 0u : 1u;

            // ---- the depth stencil state ----
            WGPUDepthStencilState depthStencil = new WGPUDepthStencilState();
            if (desc.DepthStencil.HasValue)
            {
                DepthStencilState ds = desc.DepthStencil.Value;
                depthStencil.format = WebGpuConversions.ToWgpuTextureFormat(ds.Format);
                depthStencil.depthWriteEnabled = ds.DepthWriteEnabled
                    ? WGPUOptionalBool.WGPUOptionalBool_True
                    : WGPUOptionalBool.WGPUOptionalBool_False;

                // A disabled depth test is spelled as an Always compare rather than as a flag,
                // WebGPU having no separate enable.
                depthStencil.depthCompare = ds.DepthTestEnabled
                    ? WebGpuConversions.ToWgpuCompareFunction(ds.DepthCompare)
                    : WGPUCompareFunction.WGPUCompareFunction_Always;

                // Likewise a disabled stencil is spelled as masks of zero.
                depthStencil.stencilReadMask =
                    ds.StencilEnabled ? (uint)ds.StencilReadMask : 0u;
                depthStencil.stencilWriteMask =
                    ds.StencilEnabled ? (uint)ds.StencilWriteMask : 0u;

                depthStencil.stencilFront.compare =
                    WebGpuConversions.ToWgpuCompareFunction(ds.StencilFront.Compare);
                depthStencil.stencilFront.failOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilFront.FailOp);
                depthStencil.stencilFront.depthFailOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilFront.DepthFailOp);
                depthStencil.stencilFront.passOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilFront.PassOp);

                depthStencil.stencilBack.compare =
                    WebGpuConversions.ToWgpuCompareFunction(ds.StencilBack.Compare);
                depthStencil.stencilBack.failOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilBack.FailOp);
                depthStencil.stencilBack.depthFailOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilBack.DepthFailOp);
                depthStencil.stencilBack.passOp =
                    WebGpuConversions.ToWgpuStencilOperation(ds.StencilBack.PassOp);

                depthStencil.depthBias = ds.DepthBias;
                depthStencil.depthBiasSlopeScale = ds.DepthBiasSlopeScale;
                depthStencil.depthBiasClamp = ds.DepthBiasClamp;

                wgpu.depthStencil = &depthStencil;
            }

            // ---- multisample ----
            wgpu.multisample.count = desc.Multisample.Count;
            wgpu.multisample.mask = desc.Multisample.Mask;
            wgpu.multisample.alphaToCoverageEnabled =
                desc.Multisample.AlphaToCoverageEnabled ? 1u : 0u;

            // ---- the fragment stage and its colour targets ----
            WGPUFragmentState fragment = new WGPUFragmentState();
            if (desc.Fragment.HasValue)
            {
                FragmentState fs = desc.Fragment.Value;
                fragment.module = fragmentModule!.Handle;
                fragment.entryPoint = fragmentName.View;

                ReadOnlySpan<ColorTargetState> source = fs.Targets.Span;
                for (int i = 0; i < source.Length; i++)
                {
                    ColorTargetState target = source[i];
                    targets[i] = new WGPUColorTargetState
                    {
                        format = WebGpuConversions.ToWgpuTextureFormat(target.Format),
                        writeMask = WebGpuConversions.ToWgpuColorWriteMask(target.WriteMask),
                    };

                    if (!target.Blend.HasValue)
                    {
                        continue;
                    }

                    BlendState blend = target.Blend.Value;
                    WGPUBlendState wgpuBlend = new WGPUBlendState();
                    wgpuBlend.color.srcFactor =
                        WebGpuConversions.ToWgpuBlendFactor(blend.Color.SrcFactor);
                    wgpuBlend.color.dstFactor =
                        WebGpuConversions.ToWgpuBlendFactor(blend.Color.DstFactor);
                    wgpuBlend.color.operation =
                        WebGpuConversions.ToWgpuBlendOperation(blend.Color.Operation);
                    wgpuBlend.alpha.srcFactor =
                        WebGpuConversions.ToWgpuBlendFactor(blend.Alpha.SrcFactor);
                    wgpuBlend.alpha.dstFactor =
                        WebGpuConversions.ToWgpuBlendFactor(blend.Alpha.DstFactor);
                    wgpuBlend.alpha.operation =
                        WebGpuConversions.ToWgpuBlendOperation(blend.Alpha.Operation);

                    blends[i] = wgpuBlend;

                    // Its OWN slot, so the index is the target's: Beef appended to a list and
                    // took the last element, which only lined up because it appended in order.
                    targets[i].blend = blendFirst + i;
                }

                fragment.targetCount = (nuint)source.Length;
                fragment.targets = targetFirst;
                wgpu.fragment = &fragment;
            }

            m_handle = WgpuNative.wgpuDeviceCreateRenderPipeline(device, &wgpu);
        }

        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the pipeline. Its table frees it through the device, where Beef had a
    /// destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuRenderPipelineRelease(m_handle);
            m_handle = null;
        }
    }
}
