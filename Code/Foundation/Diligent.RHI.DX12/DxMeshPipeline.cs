using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One mesh shading pipeline.
///
/// Mesh pipelines cannot be described by D3D12_GRAPHICS_PIPELINE_STATE_DESC, which has no room
/// for a mesh or amplification stage. They go through the STATE STREAM instead: a flat byte
/// buffer of tagged subobjects, each an eight byte aligned type tag followed by its value. That
/// is why this builds a buffer by hand rather than filling a struct.
///
/// The stream API lives on ID3D12Device2, so the device is queried for it.
internal sealed unsafe class DxMeshPipeline : IMeshPipeline
{
    /// What the Beef sized its stack buffer to, and more than the subobjects below need.
    private const int StreamBytes = 2048;

    private const int MaxTargets = 8;

    /// Owned, released in Cleanup.
    private ID3D12PipelineState* m_pipelineState;

    /// NOT owned.
    private DxPipelineLayout? m_layout;

    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public DxTables? Tables { get; set; }

    public IPipelineLayout Layout => m_layout!;

    public ID3D12PipelineState* Handle => m_pipelineState;

    public DxPipelineLayout? PipelineLayout => m_layout;

    public Result Initialize(ID3D12Device* device, MeshPipelineDesc desc)
    {
        m_layout = DxTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxMeshPipeline: the pipeline layout is null");
            return ErrorCode.Unknown;
        }

        DxShaderModule? msMod = DxTables.LookUp(Tables, desc.Mesh.Module);
        if (msMod == null)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxMeshPipeline: the mesh shader module is null");
            return ErrorCode.Unknown;
        }

        DxShaderModule? asMod = desc.Task.HasValue
            ? DxTables.LookUp(Tables, desc.Task.Value.Module)
            : null;

        DxShaderModule? psMod = desc.Fragment.HasValue
            ? DxTables.LookUp(Tables, desc.Fragment.Value.Shader.Module)
            : null;

        ID3D12Device2* device2 = null;
        Guid device2Iid = ID3D12Device2.IID_Guid;
        HRESULT qiHr = device->QueryInterface(&device2Iid, (void**)&device2);
        if (qiHr.Failed || (device2 == null))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxMeshPipeline: QueryInterface for ID3D12Device2 failed (0x{(uint)qiHr.Value:X8})");
            return ErrorCode.Unknown;
        }

        // The bytecode a subobject points at has to outlive the pins that read it, so it is
        // copied into the arena rather than pinned: three nested `fixed` blocks would do for
        // these three, but the stream is written in pieces and the pointers must stay good
        // across all of them.
        using DxScratch scratch = new DxScratch(ScratchBytesFor(msMod, asMod, psMod));

        try
        {
            byte* stream = stackalloc byte[StreamBytes];
            new Span<byte>(stream, StreamBytes).Clear();
            int offset = 0;

            // The root signature is a POINTER subobject, so its value IS the pointer.
            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_ROOT_SIGNATURE,
                (nint)m_layout.Handle);

            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE.D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_MS,
                Bytecode(scratch, msMod));

            if (asMod != null)
            {
                WriteSubobject(stream, ref offset,
                    D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                        .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_AS,
                    Bytecode(scratch, asMod));
            }

            if (psMod != null)
            {
                WriteSubobject(stream, ref offset,
                    D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                        .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_PS,
                    Bytecode(scratch, psMod));
            }

            ReadOnlySpan<ColorTargetState> colorTargets = desc.ColorTargets.Span;

            D3D12_BLEND_DESC blendDesc = default;
            blendDesc.AlphaToCoverageEnable = desc.Multisample.AlphaToCoverageEnabled;
            blendDesc.IndependentBlendEnable = colorTargets.Length > 1;
            for (int i = 0; (i < colorTargets.Length) && (i < MaxTargets); i++)
            {
                ColorTargetState t = colorTargets[i];
                blendDesc.RenderTarget.AsSpan()[i].RenderTargetWriteMask = (byte)t.WriteMask;
                if (!t.Blend.HasValue)
                {
                    continue;
                }

                BlendState blend = t.Blend.Value;
                blendDesc.RenderTarget.AsSpan()[i].BlendEnable = true;
                blendDesc.RenderTarget.AsSpan()[i].SrcBlend =
                    DxConversions.ToBlendFactor(blend.Color.SrcFactor);
                blendDesc.RenderTarget.AsSpan()[i].DestBlend =
                    DxConversions.ToBlendFactor(blend.Color.DstFactor);
                blendDesc.RenderTarget.AsSpan()[i].BlendOp =
                    DxConversions.ToBlendOp(blend.Color.Operation);
                blendDesc.RenderTarget.AsSpan()[i].SrcBlendAlpha =
                    DxConversions.ToBlendFactor(blend.Alpha.SrcFactor);
                blendDesc.RenderTarget.AsSpan()[i].DestBlendAlpha =
                    DxConversions.ToBlendFactor(blend.Alpha.DstFactor);
                blendDesc.RenderTarget.AsSpan()[i].BlendOpAlpha =
                    DxConversions.ToBlendOp(blend.Alpha.Operation);
            }

            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_BLEND, blendDesc);

            uint sampleMask = (desc.Multisample.Mask != 0) ? desc.Multisample.Mask
                : uint.MaxValue;
            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_SAMPLE_MASK, sampleMask);

            D3D12_RASTERIZER_DESC rasterDesc = default;
            rasterDesc.FillMode = DxConversions.ToFillMode(desc.Primitive.FillMode);
            rasterDesc.CullMode = DxConversions.ToCullMode(desc.Primitive.CullMode);
            rasterDesc.FrontCounterClockwise = desc.Primitive.FrontFace == FrontFace.CCW;
            rasterDesc.DepthClipEnable = desc.Primitive.DepthClipEnabled;
            rasterDesc.MultisampleEnable = desc.Multisample.Count > 1;
            if (desc.DepthStencil.HasValue)
            {
                rasterDesc.DepthBias = desc.DepthStencil.Value.DepthBias;
                rasterDesc.DepthBiasClamp = desc.DepthStencil.Value.DepthBiasClamp;
                rasterDesc.SlopeScaledDepthBias =
                    desc.DepthStencil.Value.DepthBiasSlopeScale;
            }

            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_RASTERIZER, rasterDesc);

            if (desc.DepthStencil.HasValue)
            {
                DepthStencilState ds = desc.DepthStencil.Value;

                D3D12_DEPTH_STENCIL_DESC dsDesc = default;
                dsDesc.DepthEnable = ds.DepthTestEnabled;
                dsDesc.DepthWriteMask = ds.DepthWriteEnabled
                    ? D3D12_DEPTH_WRITE_MASK.D3D12_DEPTH_WRITE_MASK_ALL
                    : D3D12_DEPTH_WRITE_MASK.D3D12_DEPTH_WRITE_MASK_ZERO;
                dsDesc.DepthFunc = DxConversions.ToComparisonFunc(ds.DepthCompare);
                dsDesc.StencilEnable = ds.StencilEnabled;
                dsDesc.StencilReadMask = (byte)ds.StencilReadMask;
                dsDesc.StencilWriteMask = (byte)ds.StencilWriteMask;

                dsDesc.FrontFace.StencilFailOp =
                    DxConversions.ToStencilOp(ds.StencilFront.FailOp);
                dsDesc.FrontFace.StencilDepthFailOp =
                    DxConversions.ToStencilOp(ds.StencilFront.DepthFailOp);
                dsDesc.FrontFace.StencilPassOp =
                    DxConversions.ToStencilOp(ds.StencilFront.PassOp);
                dsDesc.FrontFace.StencilFunc =
                    DxConversions.ToComparisonFunc(ds.StencilFront.Compare);

                dsDesc.BackFace.StencilFailOp =
                    DxConversions.ToStencilOp(ds.StencilBack.FailOp);
                dsDesc.BackFace.StencilDepthFailOp =
                    DxConversions.ToStencilOp(ds.StencilBack.DepthFailOp);
                dsDesc.BackFace.StencilPassOp =
                    DxConversions.ToStencilOp(ds.StencilBack.PassOp);
                dsDesc.BackFace.StencilFunc =
                    DxConversions.ToComparisonFunc(ds.StencilBack.Compare);

                WriteSubobject(stream, ref offset,
                    D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                        .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_DEPTH_STENCIL, dsDesc);

                WriteSubobject(stream, ref offset,
                    D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                        .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_DEPTH_STENCIL_FORMAT,
                    DxConversions.ToDxgiFormat(ds.Format));
            }

            D3D12_RT_FORMAT_ARRAY rtFormats = default;
            rtFormats.NumRenderTargets =
                (uint)System.Math.Min(colorTargets.Length, MaxTargets);
            for (int i = 0; (i < colorTargets.Length) && (i < MaxTargets); i++)
            {
                rtFormats.RTFormats.AsSpan()[i] = DxConversions.ToDxgiFormat(colorTargets[i].Format);
            }

            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_RENDER_TARGET_FORMATS, rtFormats);

            DXGI_SAMPLE_DESC sampleDesc = default;
            sampleDesc.Count = System.Math.Max(desc.Multisample.Count, 1);
            sampleDesc.Quality = 0;
            WriteSubobject(stream, ref offset,
                D3D12_PIPELINE_STATE_SUBOBJECT_TYPE
                    .D3D12_PIPELINE_STATE_SUBOBJECT_TYPE_SAMPLE_DESC, sampleDesc);

            D3D12_PIPELINE_STATE_STREAM_DESC streamDesc = default;
            streamDesc.SizeInBytes = (nuint)offset;
            streamDesc.pPipelineStateSubobjectStream = stream;

            ID3D12PipelineState* pipelineState = null;
            Guid iid = ID3D12PipelineState.IID_Guid;
            HRESULT hr = device2->CreatePipelineState(&streamDesc, &iid,
                (void**)&pipelineState);

            if (hr.Failed)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"DxMeshPipeline: CreatePipelineState failed (0x{(uint)hr.Value:X8})");
                return ErrorCode.Unknown;
            }

            m_pipelineState = pipelineState;
            return Result.Ok;
        }
        finally
        {
            _ = device2->Release();
        }
    }

    public void Cleanup()
    {
        if (m_pipelineState != null)
        {
            _ = m_pipelineState->Release();
            m_pipelineState = null;
        }
    }

    /// One subobject: an eight byte aligned type tag, then the value at its own alignment.
    ///
    /// The alignment is what D3D12 reads the stream by, and C# has no `alignof`, so it comes
    /// from DxScratch.AlignOf. Getting it wrong shifts every later subobject, which the runtime
    /// reads as a different type entirely.
    private static void WriteSubobject<T>(byte* buffer, ref int offset,
        D3D12_PIPELINE_STATE_SUBOBJECT_TYPE type, T value)
        where T : unmanaged
    {
        offset = (offset + 7) & ~7;
        *(D3D12_PIPELINE_STATE_SUBOBJECT_TYPE*)(buffer + offset) = type;
        offset += sizeof(D3D12_PIPELINE_STATE_SUBOBJECT_TYPE);

        int valueAlign = DxScratch.AlignOf<T>();
        offset = (offset + valueAlign - 1) & ~(valueAlign - 1);
        *(T*)(buffer + offset) = value;
        offset += sizeof(T);
    }

    /// A shader bytecode subobject whose bytes live in the arena, so the pointer stays good
    /// until the create call.
    private static D3D12_SHADER_BYTECODE Bytecode(DxScratch scratch, DxShaderModule module)
    {
        D3D12_SHADER_BYTECODE bc = default;
        bc.pShaderBytecode = scratch.AllocBytes(module.Bytecode);
        bc.BytecodeLength = (nuint)module.Bytecode.Length;
        return bc;
    }

    /// Room for the three bytecodes, which is everything this call keeps out of line.
    private static nuint ScratchBytesFor(DxShaderModule ms, DxShaderModule? task,
        DxShaderModule? fragment)
    {
        nuint total = (nuint)ms.Bytecode.Length + 16;
        if (task != null)
        {
            total += (nuint)task.Bytecode.Length + 16;
        }

        if (fragment != null)
        {
            total += (nuint)fragment.Bytecode.Length + 16;
        }

        return total;
    }
}
