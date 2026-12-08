using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One graphics pipeline state object.
///
/// D3D12 bakes rasteriser, blend, depth stencil, input layout and target formats into ONE
/// immutable object, so almost all of this is translating the RHI's description into that
/// single struct. The topology TYPE goes into the object, but the topology itself is set on the
/// command list, so both are kept.
///
/// Vertex strides are kept too: D3D12 names them when the vertex buffer is bound rather than in
/// the pipeline, so the encoder has to ask the pipeline for them.
internal sealed unsafe class DxRenderPipeline : IRenderPipeline
{
    /// The most vertex buffers and colour targets D3D12 takes, and what the Beef's fixed
    /// arrays were sized to.
    private const int MaxSlots = 8;

    private StrideSlots m_vtxStrides;

    /// Owned, released in Cleanup.
    private ID3D12PipelineState* m_pipelineState;

    /// NOT owned.
    private DxPipelineLayout? m_layout;

    private uint m_vtxBufCount;

    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public DxTables? Tables { get; set; }

    public IPipelineLayout Layout => m_layout!;

    public ID3D12PipelineState* Handle => m_pipelineState;

    public D3D_PRIMITIVE_TOPOLOGY Topology { get; private set; } =
        D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST;

    public DxPipelineLayout? PipelineLayout => m_layout;

    public uint GetVertexStride(uint slot) =>
        (slot < m_vtxBufCount) ? m_vtxStrides[(int)slot] : 0;

    public Result Initialize(ID3D12Device* device, RenderPipelineDesc d)
    {
        m_layout = DxTables.LookUp(Tables, d.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        DxShaderModule? vsMod = DxTables.LookUp(Tables, d.Vertex.Shader.Module);
        if (vsMod == null)
        {
            return ErrorCode.Unknown;
        }

        DxShaderModule? psMod = d.Fragment.HasValue
            ? DxTables.LookUp(Tables, d.Fragment.Value.Shader.Module)
            : null;

        D3D12_GRAPHICS_PIPELINE_STATE_DESC pso = default;
        pso.pRootSignature = m_layout.Handle;

        // The input elements, gathered before anything is pinned.
        List<D3D12_INPUT_ELEMENT_DESC> elems = [];
        ReadOnlySpan<VertexBufferLayout> bufs = d.Vertex.Buffers.Span;
        m_vtxBufCount = (uint)System.Math.Min(bufs.Length, MaxSlots);

        for (int i = 0; i < bufs.Length; i++)
        {
            VertexBufferLayout buf = bufs[i];
            if (i < MaxSlots)
            {
                m_vtxStrides[i] = buf.Stride;
            }

            foreach (VertexAttribute a in buf.Attributes.Span)
            {
                D3D12_INPUT_ELEMENT_DESC e = default;

                // Everything is TEXCOORD<n>. The shader cook emits the same, so a semantic
                // name carries no meaning here and the location is the whole of the match.
                e.SemanticName = (PCSTR)(byte*)SemanticName;
                e.SemanticIndex = a.ShaderLocation;
                e.Format = DxConversions.ToDxgiVertexFormat(a.Format);
                e.InputSlot = (uint)i;
                e.AlignedByteOffset = a.Offset;
                e.InputSlotClass = (buf.StepMode == VertexStepMode.Instance)
                    ? D3D12_INPUT_CLASSIFICATION
                        .D3D12_INPUT_CLASSIFICATION_PER_INSTANCE_DATA
                    : D3D12_INPUT_CLASSIFICATION.D3D12_INPUT_CLASSIFICATION_PER_VERTEX_DATA;
                e.InstanceDataStepRate = (buf.StepMode == VertexStepMode.Instance) ? 1u : 0u;
                elems.Add(e);
            }
        }

        pso.PrimitiveTopologyType =
            DxConversions.ToPrimitiveTopologyType(d.Primitive.Topology);
        Topology = DxConversions.ToPrimitiveTopology(d.Primitive.Topology);

        pso.RasterizerState.FillMode = DxConversions.ToFillMode(d.Primitive.FillMode);
        pso.RasterizerState.CullMode = DxConversions.ToCullMode(d.Primitive.CullMode);
        pso.RasterizerState.FrontCounterClockwise = d.Primitive.FrontFace == FrontFace.CCW;
        pso.RasterizerState.DepthClipEnable = d.Primitive.DepthClipEnabled;
        pso.RasterizerState.MultisampleEnable = d.Multisample.Count > 1;

        if (d.DepthStencil.HasValue)
        {
            pso.RasterizerState.DepthBias = d.DepthStencil.Value.DepthBias;
            pso.RasterizerState.DepthBiasClamp = d.DepthStencil.Value.DepthBiasClamp;
            pso.RasterizerState.SlopeScaledDepthBias =
                d.DepthStencil.Value.DepthBiasSlopeScale;
        }

        ReadOnlySpan<ColorTargetState> targets = d.Fragment.HasValue
            ? d.Fragment.Value.Targets.Span
            : default;

        pso.BlendState.AlphaToCoverageEnable = d.Multisample.AlphaToCoverageEnabled;
        pso.BlendState.IndependentBlendEnable = targets.Length > 1;

        for (int i = 0; (i < targets.Length) && (i < MaxSlots); i++)
        {
            ColorTargetState t = targets[i];
            pso.BlendState.RenderTarget.AsSpan()[i].RenderTargetWriteMask = (byte)t.WriteMask;
            if (!t.Blend.HasValue)
            {
                continue;
            }

            BlendState blend = t.Blend.Value;
            pso.BlendState.RenderTarget.AsSpan()[i].BlendEnable = true;
            pso.BlendState.RenderTarget.AsSpan()[i].SrcBlend =
                DxConversions.ToBlendFactor(blend.Color.SrcFactor);
            pso.BlendState.RenderTarget.AsSpan()[i].DestBlend =
                DxConversions.ToBlendFactor(blend.Color.DstFactor);
            pso.BlendState.RenderTarget.AsSpan()[i].BlendOp =
                DxConversions.ToBlendOp(blend.Color.Operation);
            pso.BlendState.RenderTarget.AsSpan()[i].SrcBlendAlpha =
                DxConversions.ToBlendFactor(blend.Alpha.SrcFactor);
            pso.BlendState.RenderTarget.AsSpan()[i].DestBlendAlpha =
                DxConversions.ToBlendFactor(blend.Alpha.DstFactor);
            pso.BlendState.RenderTarget.AsSpan()[i].BlendOpAlpha =
                DxConversions.ToBlendOp(blend.Alpha.Operation);
        }

        if (d.DepthStencil.HasValue)
        {
            DepthStencilState ds = d.DepthStencil.Value;
            pso.DepthStencilState.DepthEnable = ds.DepthTestEnabled;
            pso.DepthStencilState.DepthWriteMask = ds.DepthWriteEnabled
                ? D3D12_DEPTH_WRITE_MASK.D3D12_DEPTH_WRITE_MASK_ALL
                : D3D12_DEPTH_WRITE_MASK.D3D12_DEPTH_WRITE_MASK_ZERO;
            pso.DepthStencilState.DepthFunc = DxConversions.ToComparisonFunc(ds.DepthCompare);
            pso.DepthStencilState.StencilEnable = ds.StencilEnabled;
            pso.DepthStencilState.StencilReadMask = (byte)ds.StencilReadMask;
            pso.DepthStencilState.StencilWriteMask = (byte)ds.StencilWriteMask;

            pso.DepthStencilState.FrontFace.StencilFailOp =
                DxConversions.ToStencilOp(ds.StencilFront.FailOp);
            pso.DepthStencilState.FrontFace.StencilDepthFailOp =
                DxConversions.ToStencilOp(ds.StencilFront.DepthFailOp);
            pso.DepthStencilState.FrontFace.StencilPassOp =
                DxConversions.ToStencilOp(ds.StencilFront.PassOp);
            pso.DepthStencilState.FrontFace.StencilFunc =
                DxConversions.ToComparisonFunc(ds.StencilFront.Compare);

            pso.DepthStencilState.BackFace.StencilFailOp =
                DxConversions.ToStencilOp(ds.StencilBack.FailOp);
            pso.DepthStencilState.BackFace.StencilDepthFailOp =
                DxConversions.ToStencilOp(ds.StencilBack.DepthFailOp);
            pso.DepthStencilState.BackFace.StencilPassOp =
                DxConversions.ToStencilOp(ds.StencilBack.PassOp);
            pso.DepthStencilState.BackFace.StencilFunc =
                DxConversions.ToComparisonFunc(ds.StencilBack.Compare);

            pso.DSVFormat = DxConversions.ToDxgiFormat(ds.Format);
        }

        pso.NumRenderTargets = (uint)System.Math.Min(targets.Length, MaxSlots);
        for (int i = 0; (i < targets.Length) && (i < MaxSlots); i++)
        {
            pso.RTVFormats.AsSpan()[i] = DxConversions.ToDxgiFormat(targets[i].Format);
        }

        pso.SampleDesc.Count = System.Math.Max(d.Multisample.Count, 1);
        pso.SampleMask = (d.Multisample.Mask != 0) ? d.Multisample.Mask : uint.MaxValue;

        ID3D12PipelineState* pipelineState = null;
        Guid iid = ID3D12PipelineState.IID_Guid;
        HRESULT hr;

        // Three pins, each only for the create call. The Beef pointed the description at a
        // method scoped list and two spans whose memory was already fixed.
        fixed (D3D12_INPUT_ELEMENT_DESC* elemPtr = CollectionsMarshal.AsSpan(elems))
        fixed (byte* vs = vsMod.Bytecode)
        fixed (byte* ps = psMod != null ? psMod.Bytecode : default)
        {
            pso.InputLayout.pInputElementDescs = elemPtr;
            pso.InputLayout.NumElements = (uint)elems.Count;

            pso.VS.pShaderBytecode = vs;
            pso.VS.BytecodeLength = (nuint)vsMod.Bytecode.Length;

            if (psMod != null)
            {
                pso.PS.pShaderBytecode = ps;
                pso.PS.BytecodeLength = (nuint)psMod.Bytecode.Length;
            }

            hr = device->CreateGraphicsPipelineState(&pso, &iid, (void**)&pipelineState);
        }

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxRenderPipeline: CreateGraphicsPipelineState failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_pipelineState = pipelineState;
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_pipelineState != null)
        {
            _ = m_pipelineState->Release();
            m_pipelineState = null;
        }
    }

    /// The one semantic name every input element points at, in memory that never moves and is
    /// never freed.
    ///
    /// A Beef string literal's `CStr()` is a pointer into the binary, good for the life of the
    /// process, which is why the Beef could hand it straight to D3D12. A C# `u8` literal is
    /// also static data, but a pointer to it is only defined inside a `fixed` block, and this
    /// one is read at every element. So it is allocated once, here, which is the same lifetime
    /// the literal had.
    private static nint SemanticName { get; } = AllocSemanticName();

    private static nint AllocSemanticName()
    {
        ReadOnlySpan<byte> name = "TEXCOORD\0"u8;
        nint block = (nint)NativeMemory.Alloc((nuint)name.Length);
        name.CopyTo(new Span<byte>((void*)block, name.Length));
        return block;
    }

    /// Beef wrote `uint32[8]`, and an [InlineArray] is the same storage in the object rather
    /// than a second allocation beside it.
    [InlineArray(MaxSlots)]
    private struct StrideSlots
    {
        private uint m_element0;
    }
}
