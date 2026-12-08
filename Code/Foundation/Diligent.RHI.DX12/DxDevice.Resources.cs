using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// Everything the device CREATES, and everything it frees.
///
/// The second half of DxDevice, split off because the Beef's one file is 1,348 lines and the
/// two halves have nothing to say to each other: this one is the IDevice resource surface, the
/// other the device's own setup and capabilities. The same split the Render module took.
internal sealed unsafe partial class DxDevice
{
    // ==================================================================
    // Resource creation. Everything made here is handed to the CALLER, who gives it back
    // through the matching Destroy, which is what the Vulkan device does too.
    // ==================================================================

    public Result<BufferHandle> CreateBuffer(BufferDesc desc)
    {
        DxBuffer b = new DxBuffer();
        if (b.Initialize(m_device, desc).IsError)
        {
            return Result<BufferHandle>.Fail(ErrorCode.Unknown);
        }

        BufferHandle handle = m_tables.Buffers.Add(b, desc.Label);
        if (!handle.IsValid)
        {
            b.Cleanup();
            return Result<BufferHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)b.Handle, desc.Label);
        m_counters.BufferMade(desc.Size);
        return Result<BufferHandle>.Ok(handle);
    }

    public BufferDesc? Describe(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Desc;

    public void* Map(BufferHandle buffer)
    {
        DxBuffer? held = m_tables.Buffers.Get(buffer);
        return (held != null) ? held.Map() : null;
    }

    public void Unmap(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Unmap();

    /// Nothing to flush: an upload heap's memory is coherent.
    public void FlushRange(BufferHandle buffer, ulong offset, ulong size)
    {
    }

    public Result<TextureHandle> CreateTexture(TextureDesc desc)
    {
        DxTexture t = new DxTexture();
        if (t.Initialize(m_device, desc).IsError)
        {
            return Result<TextureHandle>.Fail(ErrorCode.Unknown);
        }

        TextureHandle handle = m_tables.Textures.Add(t, desc.Label);
        if (!handle.IsValid)
        {
            t.Cleanup();
            return Result<TextureHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)t.Handle, desc.Label);

        // The description's size: the driver may pad (GetResourceAllocationInfo would say).
        m_counters.TextureMade(DeviceCounterBlock.EstimateTextureBytes(desc),
            DeviceCounterBlock.CountsAsRenderTarget(desc));
        return Result<TextureHandle>.Ok(handle);
    }

    /// Refused for a texture that is not live.
    public Result<TextureViewHandle> CreateTextureView(TextureHandle texture,
        TextureViewDesc desc)
    {
        DxTexture? dxTex = m_tables.Textures.Get(texture);
        if (dxTex == null)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxDevice: the texture is not live");
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        DxTextureView v = new DxTextureView();
        if (v.Initialize(m_device, dxTex, texture, desc, m_srvHeap, m_rtvHeap, m_dsvHeap)
            .IsError)
        {
            v.Cleanup();
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        TextureViewHandle handle = m_tables.Views.Add(v, desc.Label);
        if (!handle.IsValid)
        {
            v.Cleanup();
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        return Result<TextureViewHandle>.Ok(handle);
    }

    public Result<SamplerHandle> CreateSampler(SamplerDesc desc)
    {
        DxSampler s = new DxSampler();
        if (s.Initialize(m_device, desc, m_samplerHeap).IsError)
        {
            return Result<SamplerHandle>.Fail(ErrorCode.Unknown);
        }

        SamplerHandle handle = m_tables.Samplers.Add(s, desc.Label);
        if (!handle.IsValid)
        {
            s.Cleanup();
            return Result<SamplerHandle>.Fail(ErrorCode.Unknown);
        }

        return Result<SamplerHandle>.Ok(handle);
    }

    public Result<ShaderModuleHandle> CreateShaderModule(ShaderModuleDesc desc)
    {
        DxShaderModule m = new DxShaderModule();
        if (m.Initialize(desc).IsError)
        {
            return Result<ShaderModuleHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.ShaderModules.AddOrFree(m, desc.Label);
    }

    public Result<BindGroupLayoutHandle> CreateBindGroupLayout(BindGroupLayoutDesc desc)
    {
        DxBindGroupLayout l = new DxBindGroupLayout();
        if (l.Initialize(desc).IsError)
        {
            return Result<BindGroupLayoutHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.BindGroupLayouts.AddOrFree(l, desc.Label);
    }

    public Result<BindGroupHandle> CreateBindGroup(BindGroupDesc desc)
    {
        DxBindGroup g = new DxBindGroup
        {
            Tables = m_tables,
        };

        if (g.Initialize(m_device, desc, m_cpuSrvHeap, m_cpuSamplerHeap, m_gpuSamplerHeap,
            m_samplerTables).IsError)
        {
            g.Cleanup();
            return Result<BindGroupHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.BindGroups.AddOrFree(g, desc.Label);
    }

    public Result<PipelineLayoutHandle> CreatePipelineLayout(PipelineLayoutDesc desc)
    {
        DxPipelineLayout l = new DxPipelineLayout
        {
            Tables = m_tables,
        };

        if (l.Initialize(m_device, desc).IsError)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxDevice: CreatePipelineLayout failed");
            l.Cleanup();
            return Result<PipelineLayoutHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)l.Handle, desc.Label);
        return m_tables.PipelineLayouts.AddOrFree(l, desc.Label);
    }

    public Result<PipelineCacheHandle> CreatePipelineCache(PipelineCacheDesc desc)
    {
        DxPipelineCache c = new DxPipelineCache();
        if (c.Initialize(m_device, desc).IsError)
        {
            return Result<PipelineCacheHandle>.Fail(ErrorCode.Unknown);
        }

        if (c.Handle != null)
        {
            SetDebugName((ID3D12Object*)c.Handle, desc.Label);
        }

        return m_tables.PipelineCaches.AddOrFree(c, desc.Label);
    }

    public Result<RenderPipelineHandle> CreateRenderPipeline(RenderPipelineDesc desc)
    {
        DxRenderPipeline p = new DxRenderPipeline
        {
            Tables = m_tables,
        };

        if (p.Initialize(m_device, desc).IsError)
        {
            p.Cleanup();
            return Result<RenderPipelineHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)p.Handle, desc.Label);
        return m_tables.RenderPipelines.AddOrFree(p, desc.Label);
    }

    public Result<ComputePipelineHandle> CreateComputePipeline(ComputePipelineDesc desc)
    {
        DxComputePipeline p = new DxComputePipeline
        {
            Tables = m_tables,
        };

        if (p.Initialize(m_device, desc).IsError)
        {
            p.Cleanup();
            return Result<ComputePipelineHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)p.Handle, desc.Label);
        return m_tables.ComputePipelines.AddOrFree(p, desc.Label);
    }

    public Result<IFence> CreateFence(ulong initialValue)
    {
        DxFence f = new DxFence();
        if (f.Initialize(m_device, initialValue).IsError)
        {
            f.Cleanup();
            return Result<IFence>.Fail(ErrorCode.Unknown);
        }

        return Result<IFence>.Ok(f);
    }

    public Result<QuerySetHandle> CreateQuerySet(QuerySetDesc desc)
    {
        DxQuerySet q = new DxQuerySet();
        if (q.Initialize(m_device, desc).IsError)
        {
            return Result<QuerySetHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)q.Handle, desc.Label);
        return m_tables.QuerySets.AddOrFree(q, desc.Label);
    }

    // ---- mesh shaders, refused outright when the device has none ----

    public Result<MeshPipelineHandle> CreateMeshPipeline(MeshPipelineDesc desc)
    {
        if (!MeshEnabled)
        {
            return Result<MeshPipelineHandle>.Fail(ErrorCode.NotSupported);
        }

        DxMeshPipeline p = new DxMeshPipeline
        {
            Tables = m_tables,
        };

        if (p.Initialize(m_device, desc).IsError)
        {
            p.Cleanup();
            return Result<MeshPipelineHandle>.Fail(ErrorCode.Unknown);
        }

        SetDebugName((ID3D12Object*)p.Handle, desc.Label);
        return m_tables.MeshPipelines.AddOrFree(p, desc.Label);
    }

    public void DestroyMeshPipeline(ref MeshPipelineHandle pipeline)
    {
        if (m_tables.MeshPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    // ---- ray tracing, likewise ----

    public Result<AccelStructHandle> CreateAccelStruct(AccelStructDesc desc)
    {
        if (!RtEnabled)
        {
            return Result<AccelStructHandle>.Fail(ErrorCode.NotSupported);
        }

        DxAccelStruct a = new DxAccelStruct();
        if (a.Initialize(m_device, desc).IsError)
        {
            return Result<AccelStructHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.AccelStructs.AddOrFree(a, desc.Label);
    }

    public void DestroyAccelStruct(ref AccelStructHandle accelStruct)
    {
        if (m_tables.AccelStructs.Retire(ref accelStruct))
        {
            CollectRetired();
        }
    }

    public Result<RayTracingPipelineHandle> CreateRayTracingPipeline(
        RayTracingPipelineDesc desc)
    {
        if (!RtEnabled)
        {
            return Result<RayTracingPipelineHandle>.Fail(ErrorCode.NotSupported);
        }

        DxRayTracingPipeline p = new DxRayTracingPipeline
        {
            Tables = m_tables,
        };

        if (p.Initialize(m_device, desc).IsError)
        {
            p.Cleanup();
            return Result<RayTracingPipelineHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.RayTracingPipelines.AddOrFree(p, desc.Label);
    }

    public void DestroyRayTracingPipeline(ref RayTracingPipelineHandle pipeline)
    {
        if (m_tables.RayTracingPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    /// The shader identifiers for a run of groups, packed back to back into outData.
    public Result GetShaderGroupHandles(RayTracingPipelineHandle pipeline, uint firstGroup,
        uint groupCount, Span<byte> outData)
    {
        // Looked up in the tables. The Beef cast the HANDLE to the implementation type, which
        // is a different kind of value entirely; the Vulkan port corrected the same line.
        DxRayTracingPipeline? dxPipeline = m_tables.RayTracingPipelines.Get(pipeline);
        if (dxPipeline == null)
        {
            return ErrorCode.Unknown;
        }

        if ((uint)outData.Length < groupCount * ShaderIdentifierSize)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxDevice: the output buffer is too small for the group handles");
            return ErrorCode.Unknown;
        }

        System.Collections.Generic.IReadOnlyList<string> exportNames =
            dxPipeline.GroupExportNames;

        for (uint i = 0; i < groupCount; i++)
        {
            int groupIdx = (int)(firstGroup + i);
            if (groupIdx >= exportNames.Count)
            {
                GlobalLogger.Log(LogLevel.Error, $"DxDevice: the shader group index is out of range");
                return ErrorCode.Unknown;
            }

            void* identifier = dxPipeline.GetShaderIdentifier(exportNames[groupIdx]);
            if (identifier == null)
            {
                GlobalLogger.Log(LogLevel.Error, $"DxDevice: GetShaderIdentifier answered null");
                return ErrorCode.Unknown;
            }

            new ReadOnlySpan<byte>(identifier, (int)ShaderIdentifierSize)
                .CopyTo(outData[(int)(i * ShaderIdentifierSize)..]);
        }

        return Result.Ok;
    }

    // ==================================================================
    // Reading back what a handle names.
    // ==================================================================

    public string? EntryPointOf(ShaderModuleHandle module) =>
        m_tables.ShaderModules.Get(module)?.EntryPoint;

    public ReadOnlySpan<BindGroupLayoutEntry> LayoutEntries(BindGroupLayoutHandle layout)
    {
        DxBindGroupLayout? held = m_tables.BindGroupLayouts.Get(layout);
        return (held != null) ? held.Entries : default;
    }

    public BindGroupLayoutHandle LayoutOf(BindGroupHandle group)
    {
        DxBindGroup? held = m_tables.BindGroups.Get(group);
        return (held != null) ? held.LayoutHandle : BindGroupLayoutHandle.Invalid;
    }

    public void UpdateBindless(BindGroupHandle group,
        ReadOnlySpan<BindlessUpdateEntry> entries) =>
        m_tables.BindGroups.Get(group)?.UpdateBindless(entries);

    public uint PipelineCacheDataSize(PipelineCacheHandle cache) =>
        m_tables.PipelineCaches.Get(cache)?.GetDataSize() ?? 0;

    public Result PipelineCacheData(PipelineCacheHandle cache, Span<byte> outData)
    {
        DxPipelineCache? held = m_tables.PipelineCaches.Get(cache);
        return (held != null) ? held.GetData(outData) : ErrorCode.Unknown;
    }

    public QuerySetDesc? Describe(QuerySetHandle querySet)
    {
        DxQuerySet? held = m_tables.QuerySets.Get(querySet);
        if (held == null)
        {
            return null;
        }

        return new QuerySetDesc
        {
            Type = held.Type,
            Count = held.Count,
        };
    }

    public ulong DeviceAddress(AccelStructHandle accelStruct) =>
        m_tables.AccelStructs.Get(accelStruct)?.DeviceAddress ?? 0;

    public TextureDesc? Describe(TextureHandle texture) =>
        m_tables.Textures.Get(texture)?.Desc;

    public TextureViewDesc? Describe(TextureViewHandle view) =>
        m_tables.Views.Get(view)?.Desc;

    public SamplerDesc? Describe(SamplerHandle sampler) =>
        m_tables.Samplers.Get(sampler)?.Desc;

    public bool IsLive(TextureViewHandle view) => m_tables.Views.Find(view) != null;

    public TextureHandle TextureOf(TextureViewHandle view)
    {
        DxTextureView? held = m_tables.Views.Get(view);
        return (held != null) ? held.Texture : TextureHandle.Invalid;
    }

    public string GetLabel(BufferHandle buffer) => m_tables.Buffers.GetLabel(buffer);

    public string GetLabel(TextureHandle texture) => m_tables.Textures.GetLabel(texture);

    public string GetLabel(TextureViewHandle view) => m_tables.Views.GetLabel(view);

    public string GetLabel(SamplerHandle sampler) => m_tables.Samplers.GetLabel(sampler);

    public string GetLabel(ShaderModuleHandle module) =>
        m_tables.ShaderModules.GetLabel(module);

    public string GetLabel(BindGroupLayoutHandle layout) =>
        m_tables.BindGroupLayouts.GetLabel(layout);

    public string GetLabel(BindGroupHandle group) => m_tables.BindGroups.GetLabel(group);

    public string GetLabel(PipelineLayoutHandle layout) =>
        m_tables.PipelineLayouts.GetLabel(layout);

    public string GetLabel(PipelineCacheHandle cache) =>
        m_tables.PipelineCaches.GetLabel(cache);

    public string GetLabel(RenderPipelineHandle pipeline) =>
        m_tables.RenderPipelines.GetLabel(pipeline);

    public string GetLabel(ComputePipelineHandle pipeline) =>
        m_tables.ComputePipelines.GetLabel(pipeline);

    public string GetLabel(MeshPipelineHandle pipeline) =>
        m_tables.MeshPipelines.GetLabel(pipeline);

    public string GetLabel(QuerySetHandle querySet) => m_tables.QuerySets.GetLabel(querySet);

    public string GetLabel(AccelStructHandle accelStruct) =>
        m_tables.AccelStructs.GetLabel(accelStruct);

    public string GetLabel(RayTracingPipelineHandle pipeline) =>
        m_tables.RayTracingPipelines.GetLabel(pipeline);

    // ==================================================================
    // Resource destruction. Cleanup gives up the native handles, then the object goes.
    // ==================================================================

    /// Stale at once; freed when no recording begun before it is open and the submissions that
    /// could use it have completed.
    public void DestroyBuffer(ref BufferHandle buffer)
    {
        if (m_tables.Buffers.Retire(ref buffer))
        {
            CollectRetired();
        }
    }

    /// As DestroyBuffer: stale at once, freed when the GPU is done with it.
    public void DestroyTexture(ref TextureHandle texture)
    {
        if (m_tables.Textures.Retire(ref texture))
        {
            CollectRetired();
        }
    }

    public void DestroyTextureView(ref TextureViewHandle view)
    {
        if (m_tables.Views.Retire(ref view))
        {
            CollectRetired();
        }
    }

    public void DestroySampler(ref SamplerHandle sampler)
    {
        if (m_tables.Samplers.Retire(ref sampler))
        {
            CollectRetired();
        }
    }

    public void DestroyShaderModule(ref ShaderModuleHandle module)
    {
        if (m_tables.ShaderModules.Retire(ref module))
        {
            CollectRetired();
        }
    }

    public void DestroyBindGroupLayout(ref BindGroupLayoutHandle layout)
    {
        if (m_tables.BindGroupLayouts.Retire(ref layout))
        {
            CollectRetired();
        }
    }

    public void DestroyBindGroup(ref BindGroupHandle group)
    {
        if (m_tables.BindGroups.Retire(ref group))
        {
            CollectRetired();
        }
    }

    public void DestroyPipelineLayout(ref PipelineLayoutHandle layout)
    {
        if (m_tables.PipelineLayouts.Retire(ref layout))
        {
            CollectRetired();
        }
    }

    public void DestroyPipelineCache(ref PipelineCacheHandle cache)
    {
        if (m_tables.PipelineCaches.Retire(ref cache))
        {
            CollectRetired();
        }
    }

    public void DestroyRenderPipeline(ref RenderPipelineHandle pipeline)
    {
        if (m_tables.RenderPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    public void DestroyComputePipeline(ref ComputePipelineHandle pipeline)
    {
        if (m_tables.ComputePipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    public void DestroyFence(ref IFence? fence)
    {
        if (fence is DxFence r)
        {
            r.Cleanup();
        }

        fence = null;
    }

    public void DestroyQuerySet(ref QuerySetHandle querySet)
    {
        if (m_tables.QuerySets.Retire(ref querySet))
        {
            CollectRetired();
        }
    }

    public void DestroySurface(ref ISurface? surface)
    {
        // The backend owns surfaces, so nothing is freed here.
        surface = null;
    }

    public Result<ICommandPool> CreateCommandPool(QueueType queueType)
    {
        DxCommandPool pool = new DxCommandPool();
        if (pool.Initialize(this, m_device, queueType).IsError)
        {
            pool.Cleanup();
            return Result<ICommandPool>.Fail(ErrorCode.Unknown);
        }

        return Result<ICommandPool>.Ok(pool);
    }

    public void DestroyCommandPool(ref ICommandPool? pool)
    {
        if (pool is DxCommandPool p)
        {
            p.Cleanup();
        }

        pool = null;
    }

    public Result<ISwapChain> CreateSwapChain(ISurface surface, SwapChainDesc desc)
    {
        if (surface is not DxSurface dxSurface)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxDevice: the surface is not a DxSurface");
            return Result<ISwapChain>.Fail(ErrorCode.Unknown);
        }

        // A swap chain is created AGAINST a queue, which is what it presents on, so there has
        // to be one.
        if ((m_graphicsQueues.Count == 0) || (m_adapter == null))
        {
            return Result<ISwapChain>.Fail(ErrorCode.Unknown);
        }

        DxSwapChain sc = new DxSwapChain
        {
            Tables = m_tables,
        };

        if (sc.Initialize(m_device, m_adapter.Factory, m_graphicsQueues[0].Handle, dxSurface,
            desc, m_srvHeap, m_rtvHeap, m_dsvHeap).IsError)
        {
            sc.Cleanup();
            return Result<ISwapChain>.Fail(ErrorCode.Unknown);
        }

        return Result<ISwapChain>.Ok(sc);
    }

    public void DestroySwapChain(ref ISwapChain? swapChain)
    {
        if (swapChain is DxSwapChain r)
        {
            r.Cleanup();
        }

        swapChain = null;
    }

    // ==================================================================
    // Freeing a retired resource. One closure per kind, which the tables hold.
    // ==================================================================

    private void FreeBuffer(object held)
    {
        DxBuffer buffer = (DxBuffer)held;
        m_counters.BufferFreed(buffer.Desc.Size);
        buffer.Cleanup();
    }

    private void FreeTexture(object held)
    {
        DxTexture texture = (DxTexture)held;
        m_counters.TextureFreed(DeviceCounterBlock.EstimateTextureBytes(texture.Desc),
            DeviceCounterBlock.CountsAsRenderTarget(texture.Desc));
        texture.Cleanup();
    }

    private void FreeTextureView(object held) => ((DxTextureView)held).Cleanup();

    private void FreeSampler(object held) => ((DxSampler)held).Cleanup();

    /// Every kind past the first four, known by its type. A bind group layout holds nothing of
    /// D3D12's to release, which is why it has no arm.
    private void FreeOther(object held)
    {
        switch (held)
        {
            case DxShaderModule x:
                x.Cleanup();
                break;

            case DxBindGroup x:
                x.Cleanup();
                break;

            case DxPipelineLayout x:
                x.Cleanup();
                break;

            case DxPipelineCache x:
                x.Cleanup();
                break;

            case DxRenderPipeline x:
                x.Cleanup();
                break;

            case DxComputePipeline x:
                x.Cleanup();
                break;

            case DxMeshPipeline x:
                x.Cleanup();
                break;

            case DxQuerySet x:
                x.Cleanup();
                break;

            case DxAccelStruct x:
                x.Cleanup();
                break;

            case DxRayTracingPipeline x:
                x.Cleanup();
                break;

            default:
                break;
        }
    }

    /// The blit pipeline: a fullscreen triangle generated from the vertex id, sampling one
    /// texture. D3D12 has no blit of its own, so Blit and GenerateMipmaps draw with this.
    ///
    /// The HLSL is compiled at RUN TIME through D3DCompile rather than cooked, because it is
    /// three lines that never change and cooking it would put a backend's private shader into
    /// the asset pipeline. D3DCompile lives in D3DCOMPILER_47.dll, which is why it had to be
    /// added to the binding's NativeMethods.txt for this port.
    private void CreateBlitPipeline()
    {
        ReadOnlySpan<byte> vsSource = """
            struct VSOutput {
                float4 Position : SV_Position;
                float2 UV : TEXCOORD0;
            };
            VSOutput main(uint vertexId : SV_VertexID) {
                VSOutput output;
                output.UV = float2((vertexId << 1) & 2, vertexId & 2);
                output.Position = float4(output.UV * float2(2, -2) + float2(-1, 1), 0, 1);
                return output;
            }
            """u8;

        ReadOnlySpan<byte> psSource = """
            Texture2D srcTexture : register(t0);
            SamplerState srcSampler : register(s0);
            float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
                return srcTexture.Sample(srcSampler, uv);
            }
            """u8;

        ID3DBlob* errorBlob = null;

        try
        {
            ID3DBlob* vsBlob = null;
            HRESULT hr = PInvoke.D3DCompile(vsSource, null, null, null, "main", "vs_5_0", 0,
                0, &vsBlob, &errorBlob);

            if (hr.Failed)
            {
                if (errorBlob != null)
                {
                    GlobalLogger.Log(LogLevel.Error, $"DxDevice: the blit vertex shader did not compile: {DxStrings.FromBlob(errorBlob)}");
                }

                return;
            }

            m_blitVsBlob = vsBlob;

            if (errorBlob != null)
            {
                _ = errorBlob->Release();
                errorBlob = null;
            }

            ID3DBlob* psBlob = null;
            hr = PInvoke.D3DCompile(psSource, null, null, null, "main", "ps_5_0", 0, 0,
                &psBlob, &errorBlob);

            if (hr.Failed)
            {
                if (errorBlob != null)
                {
                    GlobalLogger.Log(LogLevel.Error, $"DxDevice: the blit pixel shader did not compile: {DxStrings.FromBlob(errorBlob)}");
                }

                _ = m_blitVsBlob->Release();
                m_blitVsBlob = null;
                return;
            }

            m_blitPsBlob = psBlob;

            if (errorBlob != null)
            {
                _ = errorBlob->Release();
                errorBlob = null;
            }

            // One SRV table at t0, and a STATIC linear clamp sampler at s0: a static sampler
            // costs no descriptor and no heap slot, which suits a pipeline that binds one
            // texture.
            D3D12_DESCRIPTOR_RANGE srvRange = default;
            srvRange.RangeType = D3D12_DESCRIPTOR_RANGE_TYPE
                .D3D12_DESCRIPTOR_RANGE_TYPE_SRV;
            srvRange.NumDescriptors = 1;
            srvRange.BaseShaderRegister = 0;
            srvRange.RegisterSpace = 0;
            srvRange.OffsetInDescriptorsFromTableStart = 0;

            D3D12_ROOT_PARAMETER rootParam = default;
            rootParam.ParameterType = D3D12_ROOT_PARAMETER_TYPE
                .D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
            rootParam.ShaderVisibility =
                D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_PIXEL;
            rootParam.DescriptorTable.NumDescriptorRanges = 1;
            rootParam.DescriptorTable.pDescriptorRanges = &srvRange;

            D3D12_STATIC_SAMPLER_DESC staticSampler = default;
            staticSampler.Filter = D3D12_FILTER.D3D12_FILTER_MIN_MAG_MIP_LINEAR;
            staticSampler.AddressU =
                D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
            staticSampler.AddressV =
                D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
            staticSampler.AddressW =
                D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
            staticSampler.MaxAnisotropy = 1;
            staticSampler.ComparisonFunc =
                D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_NEVER;
            staticSampler.MinLOD = 0;
            staticSampler.MaxLOD = float.MaxValue;
            staticSampler.ShaderVisibility =
                D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_PIXEL;

            D3D12_ROOT_SIGNATURE_DESC rsDesc = default;
            rsDesc.NumParameters = 1;
            rsDesc.pParameters = &rootParam;
            rsDesc.NumStaticSamplers = 1;
            rsDesc.pStaticSamplers = &staticSampler;

            ID3DBlob* signatureBlob = null;
            try
            {
                hr = PInvoke.D3D12SerializeRootSignature(&rsDesc,
                    D3D_ROOT_SIGNATURE_VERSION.D3D_ROOT_SIGNATURE_VERSION_1, &signatureBlob,
                    &errorBlob);

                if (hr.Failed)
                {
                    if (errorBlob != null)
                    {
                        GlobalLogger.Log(LogLevel.Error, $"DxDevice: the blit root signature did not serialise: {DxStrings.FromBlob(errorBlob)}");
                    }

                    return;
                }

                ID3D12RootSignature* rootSig = null;
                Guid iid = ID3D12RootSignature.IID_Guid;
                if (m_device->CreateRootSignature(0, signatureBlob->GetBufferPointer(),
                    signatureBlob->GetBufferSize(), &iid, (void**)&rootSig).Succeeded)
                {
                    m_blitRootSignature = rootSig;
                }
            }
            finally
            {
                if (signatureBlob != null)
                {
                    _ = signatureBlob->Release();
                }
            }
        }
        finally
        {
            if (errorBlob != null)
            {
                _ = errorBlob->Release();
            }
        }
    }
}
