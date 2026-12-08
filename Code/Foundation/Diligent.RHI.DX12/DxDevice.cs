using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.System.Com;

namespace Diligent.RHI.DX12;

/// The D3D12 device: its queues, its descriptor heaps, and everything created on it.
///
/// OWNERSHIP, which is the bulk of what this type does. It owns the D3D12 device, every queue,
/// and eight descriptor heaps. Everything it creates is handed to the caller, who gives it back
/// through the matching Destroy, exactly as the Vulkan device does.
///
/// The heaps are sized for their Tier 1 guarantees rather than guessed. The shader visible SRV
/// heap is a million descriptors because per pool staging blocks, frames in flight times job
/// slots times a thousand each, exhausted a 64K heap under multi view loads: allocation then
/// fails, SetBindGroup goes stale, and draws sample garbage. The sampler heap is capped at 2048
/// BY D3D12, which is why sampler tables are baked rather than staged.
internal sealed unsafe partial class DxDevice : IDevice, IDisposable
{
    /// D3D12_SHADER_IDENTIFIER_SIZE_IN_BYTES.
    private const uint ShaderIdentifierSize = 32;

    /// What its encoders recorded and its resources hold (IDevice.Counters).
    private readonly DeviceCounterBlock m_counters = new DeviceCounterBlock();

    /// When a destroyed resource may go: its queues report their submissions and their pools
    /// their recordings.
    private readonly SubmissionTracker m_tracker = new SubmissionTracker();

    private readonly List<DxQueue> m_graphicsQueues = [];

    private readonly List<DxQueue> m_computeQueues = [];

    private readonly List<DxQueue> m_transferQueues = [];

    // CPU side staging heaps, single slot at a time.
    private readonly DxDescriptorHeapAllocator m_rtvHeap = new DxDescriptorHeapAllocator();

    private readonly DxDescriptorHeapAllocator m_dsvHeap = new DxDescriptorHeapAllocator();

    private readonly DxDescriptorHeapAllocator m_srvHeap = new DxDescriptorHeapAllocator();

    private readonly DxDescriptorHeapAllocator m_samplerHeap =
        new DxDescriptorHeapAllocator();

    // Shader visible, which is what a command list can actually bind.
    private readonly DxGpuDescriptorHeap m_gpuSrvHeap = new DxGpuDescriptorHeap();

    private readonly DxGpuDescriptorHeap m_gpuSamplerHeap = new DxGpuDescriptorHeap();

    /// Shared shader visible sampler tables over m_gpuSamplerHeap.
    private readonly DxSamplerTables m_samplerTables = new DxSamplerTables();

    // Not shader visible; bind groups write their descriptors here and they are staged in.
    private readonly DxGpuDescriptorHeap m_cpuSrvHeap = new DxGpuDescriptorHeap();

    private readonly DxGpuDescriptorHeap m_cpuSamplerHeap = new DxGpuDescriptorHeap();

    private readonly Dictionary<DXGI_FORMAT, nint> m_blitPsoCache = [];

    /// Guards the blit pipeline cache. A plain object where the Beef held a `Monitor`.
    private readonly object m_blitGate = new object();

    private readonly DxTables m_tables;

    /// Owned, released in Destroy.
    private ID3D12Device* m_device;

    /// Owned, released in Destroy.
    private ID3D12InfoQueue* m_infoQueue;

    /// NOT owned, the adapter outlives its devices.
    private DxAdapter? m_adapter;

    private DeviceFeatures m_features = new DeviceFeatures();

    // Cached command signatures for indirect execution, all owned and released in Destroy.
    private ID3D12CommandSignature* m_drawSignature;

    private ID3D12CommandSignature* m_drawIndexedSignature;

    private ID3D12CommandSignature* m_dispatchSignature;

    private ID3D12CommandSignature* m_dispatchMeshSignature;

    // The internal blit pipeline: a fullscreen triangle that samples one texture. Used by Blit
    // and GenerateMipmaps, which D3D12 has no built in for.
    private ID3D12RootSignature* m_blitRootSignature;

    /// Owned, and the bytecode points INTO it.
    private ID3DBlob* m_blitVsBlob;

    private ID3DBlob* m_blitPsBlob;

    public DxDevice() =>
        m_tables = new DxTables(m_tracker, FreeBuffer, FreeTexture, FreeTextureView,
            FreeSampler, FreeOther);

    public SubmissionTracker Tracker => m_tracker;

    public DxTables Tables => m_tables;

    // ---- what the rest of the backend reaches for ----
    public ID3D12Device* Handle => m_device;

    public DxAdapter? Adapter => m_adapter;

    /// The counts its encoders, queues and resources bump.
    public DeviceCounterBlock CounterBlock => m_counters;

    public DxDescriptorHeapAllocator RtvHeap => m_rtvHeap;

    public DxDescriptorHeapAllocator DsvHeap => m_dsvHeap;

    public DxDescriptorHeapAllocator SrvHeap => m_srvHeap;

    public DxDescriptorHeapAllocator SamplerHeap => m_samplerHeap;

    public DxGpuDescriptorHeap GpuSrvHeap => m_gpuSrvHeap;

    public DxGpuDescriptorHeap GpuSamplerHeap => m_gpuSamplerHeap;

    public DxGpuDescriptorHeap CpuSrvHeap => m_cpuSrvHeap;

    public DxGpuDescriptorHeap CpuSamplerHeap => m_cpuSamplerHeap;

    public ID3D12CommandSignature* DrawSignature => m_drawSignature;

    public ID3D12CommandSignature* DrawIndexedSignature => m_drawIndexedSignature;

    public ID3D12CommandSignature* DispatchSignature => m_dispatchSignature;

    public ID3D12CommandSignature* DispatchMeshSignature => m_dispatchMeshSignature;

    public ID3D12RootSignature* BlitRootSignature => m_blitRootSignature;

    public bool MeshEnabled { get; private set; }

    public bool RtEnabled { get; private set; }

    // ---- IDevice ----
    public DeviceType Type => DeviceType.DX12;

    public DeviceFeatures Features => m_features;

    /// DXIL, always: there is no other cook D3D12 accepts.
    public ShaderFormat PreferredShaderFormat => ShaderFormat.DXIL;

    /// D3D12 and the RHI agree on clip space, so nothing has to be flipped.
    public bool NeedsClipSpaceYFlip => false;

    public uint ShaderGroupHandleSize { get; private set; }

    public uint ShaderGroupHandleAlignment { get; private set; }

    public uint ShaderGroupBaseAlignment { get; private set; }

    public uint MaxColorDepthSampleCount
    {
        get
        {
            if (SampleCountSupported(4))
            {
                // The engine ceiling; 8x is out of scope.
                return 4;
            }

            return SampleCountSupported(2) ? 2u : 1u;
        }
    }

    public DeviceCounters Counters() => m_counters.Snapshot();

    /// Frees the retired resources no recording and no queue can still use. After each submit,
    /// each destroy and each idle.
    public void CollectRetired()
    {
        SubmissionTracker.QueueValues completed = default;
        for (int queue = 0; queue < SubmissionTracker.MaxQueues; queue++)
        {
            // A slot no queue took holds nothing back.
            completed[queue] = ulong.MaxValue;
        }

        Read(m_graphicsQueues);
        Read(m_computeQueues);
        Read(m_transferQueues);
        m_tracker.Collect(completed);

        void Read(List<DxQueue> queues)
        {
            foreach (DxQueue queue in queues)
            {
                if (queue.Timeline.IsValid)
                {
                    completed[queue.Timeline.Slot] = queue.Timeline.Completed;
                }
            }
        }
    }

    /// The local (device) memory segment's budget and this process's use of it.
    public bool MemoryBudget(out ulong budgetBytes, out ulong usedBytes)
    {
        budgetBytes = 0;
        usedBytes = 0;

        if ((m_adapter == null) || (m_adapter.Handle == null))
        {
            return false;
        }

        IDXGIAdapter3* adapter3 = null;
        Guid iid = IDXGIAdapter3.IID_Guid;
        if (m_adapter.Handle->QueryInterface(&iid, (void**)&adapter3).Failed
            || (adapter3 == null))
        {
            return false;
        }

        try
        {
            DXGI_QUERY_VIDEO_MEMORY_INFO info = default;
            if (adapter3->QueryVideoMemoryInfo(0,
                DXGI_MEMORY_SEGMENT_GROUP.DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &info).Failed)
            {
                return false;
            }

            budgetBytes = info.Budget;
            usedBytes = info.CurrentUsage;
            return true;
        }
        finally
        {
            _ = adapter3->Release();
        }
    }

    /// A statistics query resolves to D3D12's own eleven counter record.
    public uint QueryResultSize(QueryType type) =>
        (type == QueryType.PipelineStatistics)
            ? (uint)sizeof(D3D12_QUERY_DATA_PIPELINE_STATISTICS)
            : 8;

    public PipelineStatistics DecodePipelineStatistics(ReadOnlySpan<byte> result)
    {
        PipelineStatistics statistics = new PipelineStatistics();

        // A SPAN rather than the Beef's raw pointer, so the length is checked rather than
        // trusted: a short buffer read as the record is eleven counters of adjacent memory.
        if (result.Length < sizeof(D3D12_QUERY_DATA_PIPELINE_STATISTICS))
        {
            return statistics;
        }

        fixed (byte* raw = result)
        {
            D3D12_QUERY_DATA_PIPELINE_STATISTICS* d3d =
                (D3D12_QUERY_DATA_PIPELINE_STATISTICS*)raw;
            statistics.InputVertices = d3d->IAVertices;
            statistics.InputPrimitives = d3d->IAPrimitives;
            statistics.VertexInvocations = d3d->VSInvocations;
            statistics.ClippingPrimitives = d3d->CPrimitives;
            statistics.FragmentInvocations = d3d->PSInvocations;
            statistics.ComputeInvocations = d3d->CSInvocations;
        }

        return statistics;
    }

    public Result Initialize(DxAdapter adapter, DeviceDesc desc)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        m_adapter = adapter;

        ID3D12Device* device = null;
        Guid deviceIid = ID3D12Device.IID_Guid;
        HRESULT hr = PInvoke.D3D12CreateDevice((IUnknown*)adapter.Handle,
            D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_0, &deviceIid, (void**)&device);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxDevice: D3D12CreateDevice failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_device = device;

        // Two debug layer warnings fire on every clear that does not match the optimised clear
        // value, which is most of them, so they are filtered rather than read past.
        ID3D12InfoQueue* infoQueue = null;
        Guid infoIid = ID3D12InfoQueue.IID_Guid;
        if (m_device->QueryInterface(&infoIid, (void**)&infoQueue).Succeeded)
        {
            m_infoQueue = infoQueue;

            D3D12_MESSAGE_ID* suppressIds = stackalloc D3D12_MESSAGE_ID[2];
            suppressIds[0] = D3D12_MESSAGE_ID
                .D3D12_MESSAGE_ID_CLEARRENDERTARGETVIEW_MISMATCHINGCLEARVALUE;
            suppressIds[1] = D3D12_MESSAGE_ID
                .D3D12_MESSAGE_ID_CLEARDEPTHSTENCILVIEW_MISMATCHINGCLEARVALUE;

            D3D12_INFO_QUEUE_FILTER filter = default;
            filter.DenyList.NumIDs = 2;
            filter.DenyList.pIDList = suppressIds;
            _ = m_infoQueue->AddStorageFilterEntries(&filter);
        }

        _ = m_rtvHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 256);
        _ = m_dsvHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_DSV, 64);
        _ = m_srvHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 4096);
        _ = m_samplerHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER, 256);

        _ = m_gpuSrvHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 1000000, true);
        _ = m_gpuSamplerHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER, 2048, true);
        m_samplerTables.Initialize(m_device, m_gpuSamplerHeap);

        _ = m_cpuSrvHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 65536, false);
        _ = m_cpuSamplerHeap.Initialize(m_device,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER, 2048, false);

        // At least one graphics queue, whatever was asked for. A queue that fails to open
        // stops the run for its type rather than leaving a hole in the list.
        CreateQueues(m_graphicsQueues, QueueType.Graphics,
            System.Math.Max(desc.GraphicsQueueCount, 1));
        CreateQueues(m_computeQueues, QueueType.Compute, desc.ComputeQueueCount);
        CreateQueues(m_transferQueues, QueueType.Transfer, desc.TransferQueueCount);

        CreateIndirectCommandSignatures();
        CreateBlitPipeline();
        DetectExtensionSupport();

        m_features = adapter.BuildFeatures();

        // Fixed by D3D12 rather than queried, and only meaningful once ray tracing is known to
        // be there.
        if (RtEnabled)
        {
            ShaderGroupHandleSize = PInvoke.D3D12_SHADER_IDENTIFIER_SIZE_IN_BYTES;
            ShaderGroupHandleAlignment =
                PInvoke.D3D12_RAYTRACING_SHADER_RECORD_BYTE_ALIGNMENT;
            ShaderGroupBaseAlignment = PInvoke.D3D12_RAYTRACING_SHADER_TABLE_BYTE_ALIGNMENT;
        }

        return Result.Ok;
    }

    /// NON NULLABLE, as IDevice declares and as VulkanDevice answers: an index past the end
    /// falls back to graphics rather than handing back nothing and failing the frame. The Beef
    /// could answer null, and a caller that checked for it is now checking what cannot happen.
    public IQueue GetQueue(QueueType type, uint index = 0)
    {
        List<DxQueue> list = QueuesFor(type);
        if (index < list.Count)
        {
            return list[(int)index];
        }

        return m_graphicsQueues[0];
    }

    public uint GetQueueCount(QueueType type) => (uint)QueuesFor(type).Count;

    public bool IsLost() => m_device->GetDeviceRemovedReason().Failed;

    public void WaitIdle()
    {
        foreach (DxQueue q in m_graphicsQueues)
        {
            q.WaitIdle();
        }

        foreach (DxQueue q in m_computeQueues)
        {
            q.WaitIdle();
        }

        foreach (DxQueue q in m_transferQueues)
        {
            q.WaitIdle();
        }

        // A natural point to empty the queue: the GPU is idle, so whatever it was going to
        // complain about it has complained about by now.
        DrainDebugMessages();
        CollectRetired();
    }

    public void Destroy()
    {
        if (m_device == null)
        {
            return;
        }

        WaitIdle();

        // Freed while the D3D12 device still lives: the device is idle and going.
        m_tables.FreeAll();
        m_tracker.FreeAll();
        m_tables.Dispose();

        foreach (DxQueue q in m_graphicsQueues)
        {
            q.Cleanup();
        }

        foreach (DxQueue q in m_computeQueues)
        {
            q.Cleanup();
        }

        foreach (DxQueue q in m_transferQueues)
        {
            q.Cleanup();
        }

        m_graphicsQueues.Clear();
        m_computeQueues.Clear();
        m_transferQueues.Clear();

        foreach (nint pso in m_blitPsoCache.Values)
        {
            _ = ((ID3D12PipelineState*)pso)->Release();
        }

        m_blitPsoCache.Clear();

        if (m_blitVsBlob != null)
        {
            _ = m_blitVsBlob->Release();
            m_blitVsBlob = null;
        }

        if (m_blitPsBlob != null)
        {
            _ = m_blitPsBlob->Release();
            m_blitPsBlob = null;
        }

        if (m_blitRootSignature != null)
        {
            _ = m_blitRootSignature->Release();
            m_blitRootSignature = null;
        }

        Release(ref m_drawSignature);
        Release(ref m_drawIndexedSignature);
        Release(ref m_dispatchSignature);
        Release(ref m_dispatchMeshSignature);

        m_cpuSrvHeap.Destroy();
        m_cpuSamplerHeap.Destroy();
        m_gpuSrvHeap.Destroy();
        m_gpuSamplerHeap.Destroy();
        m_rtvHeap.Destroy();
        m_dsvHeap.Destroy();
        m_srvHeap.Destroy();
        m_samplerHeap.Destroy();

        if (m_infoQueue != null)
        {
            _ = m_infoQueue->Release();
            m_infoQueue = null;
        }

        if (m_device != null)
        {
            _ = m_device->Release();
            m_device = null;
        }

        static void Release(ref ID3D12CommandSignature* sig)
        {
            if (sig != null)
            {
                _ = sig->Release();
                sig = null;
            }
        }
    }

    /// Destroy by another name, as VulkanDevice answers it: the device owns disposables (its
    /// tables), which is what CA1001 asks about, and Destroy is already that cleanup.
    public void Dispose() => Destroy();

    public bool SupportsSampleCount(uint count) => SampleCountSupported(count);

    /// Asked of the driver per format rather than answered with one broad capability set.
    ///
    /// Claiming the same set for everything is not merely imprecise: it reports support for
    /// formats D3D12 cannot represent at all. ASTC is the concrete case, having no DXGI
    /// spelling, so a caller told "supported" would upload and sample garbage where Vulkan and
    /// WebGPU correctly skip.
    public FormatSupport GetFormatSupport(TextureFormat format)
    {
        DXGI_FORMAT dxgi = DxConversions.ToDxgiFormat(format);
        if (dxgi == DXGI_FORMAT.DXGI_FORMAT_UNKNOWN)
        {
            // No DXGI spelling at all: ASTC, ETC and so on.
            return FormatSupport.Unsupported;
        }

        D3D12_FEATURE_DATA_FORMAT_SUPPORT fs = default;
        fs.Format = dxgi;
        if (m_device->CheckFeatureSupport(D3D12_FEATURE.D3D12_FEATURE_FORMAT_SUPPORT, &fs,
            (uint)sizeof(D3D12_FEATURE_DATA_FORMAT_SUPPORT)).Failed)
        {
            return FormatSupport.Unsupported;
        }

        FormatSupport support = FormatSupport.Unsupported;
        D3D12_FORMAT_SUPPORT1 s1 = fs.Support1;

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_TEXTURE2D))
        {
            support |= FormatSupport.Texture;
        }

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_RENDER_TARGET))
        {
            support |= FormatSupport.ColorAttachment;
        }

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_DEPTH_STENCIL))
        {
            support |= FormatSupport.DepthStencil;
        }

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_BUFFER))
        {
            support |= FormatSupport.Buffer;
        }

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_IA_VERTEX_BUFFER))
        {
            support |= FormatSupport.VertexBuffer;
        }

        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_BLENDABLE))
        {
            support |= FormatSupport.BlendableColor;
        }

        // SHADER_SAMPLE is "can be sampled with a filtering sampler"; a point only format
        // exposes SHADER_LOAD without it.
        if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_SHADER_SAMPLE))
        {
            support |= FormatSupport.LinearFilter;
        }

        if (s1.HasFlag(
            D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_TYPED_UNORDERED_ACCESS_VIEW))
        {
            support |= FormatSupport.StorageTexture;
            if (s1.HasFlag(D3D12_FORMAT_SUPPORT1.D3D12_FORMAT_SUPPORT1_BUFFER))
            {
                support |= FormatSupport.StorageBuffer;
            }
        }

        return support;
    }

    /// The blit pipeline state for one render target format, made on first use.
    ///
    /// A pipeline state bakes its target format, so there is one per format rather than one
    /// overall. LOCKED, because render bundles record on job system workers and two could ask
    /// for the same format at once.
    public ID3D12PipelineState* GetOrCreateBlitPSO(DXGI_FORMAT format)
    {
        if (m_blitRootSignature == null)
        {
            return null;
        }

        lock (m_blitGate)
        {
            if (m_blitPsoCache.TryGetValue(format, out nint existing))
            {
                return (ID3D12PipelineState*)existing;
            }

            D3D12_GRAPHICS_PIPELINE_STATE_DESC psd = default;
            psd.pRootSignature = m_blitRootSignature;
            psd.VS.pShaderBytecode = m_blitVsBlob->GetBufferPointer();
            psd.VS.BytecodeLength = m_blitVsBlob->GetBufferSize();
            psd.PS.pShaderBytecode = m_blitPsBlob->GetBufferPointer();
            psd.PS.BytecodeLength = m_blitPsBlob->GetBufferSize();
            psd.InputLayout.pInputElementDescs = null;
            psd.InputLayout.NumElements = 0;
            psd.PrimitiveTopologyType =
                D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
            psd.RasterizerState.FillMode = D3D12_FILL_MODE.D3D12_FILL_MODE_SOLID;
            psd.RasterizerState.CullMode = D3D12_CULL_MODE.D3D12_CULL_MODE_NONE;
            psd.RasterizerState.DepthClipEnable = false;
            psd.BlendState.RenderTarget.AsSpan()[0].BlendEnable = false;
            psd.BlendState.RenderTarget.AsSpan()[0].RenderTargetWriteMask = 0x0F;
            psd.DepthStencilState.DepthEnable = false;
            psd.DepthStencilState.StencilEnable = false;
            psd.DSVFormat = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
            psd.NumRenderTargets = 1;
            psd.RTVFormats.AsSpan()[0] = format;
            psd.SampleDesc.Count = 1;
            psd.SampleMask = uint.MaxValue;

            ID3D12PipelineState* newPso = null;
            Guid iid = ID3D12PipelineState.IID_Guid;
            if (m_device->CreateGraphicsPipelineState(&psd, &iid, (void**)&newPso).Succeeded)
            {
                m_blitPsoCache[format] = (nint)newPso;
                return newPso;
            }

            return null;
        }
    }

    private void CreateQueues(List<DxQueue> into, QueueType type, uint count)
    {
        for (uint i = 0; i < count; i++)
        {
            DxQueue q = new DxQueue();
            if (q.Initialize(m_device, type, this).IsError)
            {
                q.Cleanup();
                break;
            }

            into.Add(q);
        }
    }

    private List<DxQueue> QueuesFor(QueueType t) => t switch
    {
        QueueType.Graphics => m_graphicsQueues,
        QueueType.Compute => m_computeQueues,
        QueueType.Transfer => m_transferQueues,
        _ => m_graphicsQueues,
    };

    /// Report and clear whatever the debug layer has stored.
    ///
    /// The info queue is a RING that fills and then silently drops, so it has to be emptied or
    /// it stops being useful. Only warnings and worse are reported; the info tier is mostly
    /// state-setting chatter.
    private void DrainDebugMessages()
    {
        if (m_infoQueue == null)
        {
            return;
        }

        ulong count = m_infoQueue->GetNumStoredMessages();
        for (ulong i = 0; i < count; i++)
        {
            nuint len = 0;
            _ = m_infoQueue->GetMessage(i, null, &len);
            if (len == 0)
            {
                continue;
            }

            // The message is variable length, with its description trailing the struct, so the
            // queue is asked for the size first and the buffer sized to it.
            byte[] buffer = new byte[len];
            fixed (byte* raw = buffer)
            {
                D3D12_MESSAGE* msg = (D3D12_MESSAGE*)raw;
                if (m_infoQueue->GetMessage(i, msg, &len).Value != 0)
                {
                    continue;
                }

                if (msg->Severity > D3D12_MESSAGE_SEVERITY.D3D12_MESSAGE_SEVERITY_WARNING)
                {
                    continue;
                }

                string severity =
                    (msg->Severity == D3D12_MESSAGE_SEVERITY.D3D12_MESSAGE_SEVERITY_ERROR)
                        ? "ERROR"
                        : (msg->Severity
                            == D3D12_MESSAGE_SEVERITY.D3D12_MESSAGE_SEVERITY_WARNING)
                            ? "WARN"
                            : "CORRUPT";

                string text = DxStrings.FromUtf8(msg->pDescription,
                    (int)msg->DescriptionByteLength);
                GlobalLogger.Log(LogLevel.Error, $"DX12 {severity}: {text}");
            }
        }

        m_infoQueue->ClearStoredMessages();
    }

    /// The indirect argument layouts, cached once because a command signature is immutable and
    /// every indirect draw needs one. The strides are the D3D12 argument structs: four, five
    /// and three uint32 respectively.
    private void CreateIndirectCommandSignatures()
    {
        D3D12_INDIRECT_ARGUMENT_DESC argDesc = default;
        D3D12_COMMAND_SIGNATURE_DESC sigDesc = default;
        sigDesc.NumArgumentDescs = 1;
        sigDesc.pArgumentDescs = &argDesc;
        sigDesc.NodeMask = 0;

        Guid iid = ID3D12CommandSignature.IID_Guid;

        argDesc.Type = D3D12_INDIRECT_ARGUMENT_TYPE.D3D12_INDIRECT_ARGUMENT_TYPE_DRAW;
        sigDesc.ByteStride = 16;
        fixed (ID3D12CommandSignature** sig = &m_drawSignature)
        {
            _ = m_device->CreateCommandSignature(&sigDesc, null, &iid, (void**)sig);
        }

        argDesc.Type =
            D3D12_INDIRECT_ARGUMENT_TYPE.D3D12_INDIRECT_ARGUMENT_TYPE_DRAW_INDEXED;
        sigDesc.ByteStride = 20;
        fixed (ID3D12CommandSignature** sig = &m_drawIndexedSignature)
        {
            _ = m_device->CreateCommandSignature(&sigDesc, null, &iid, (void**)sig);
        }

        argDesc.Type = D3D12_INDIRECT_ARGUMENT_TYPE.D3D12_INDIRECT_ARGUMENT_TYPE_DISPATCH;
        sigDesc.ByteStride = 12;
        fixed (ID3D12CommandSignature** sig = &m_dispatchSignature)
        {
            _ = m_device->CreateCommandSignature(&sigDesc, null, &iid, (void**)sig);
        }
    }

    /// What this device can do beyond the base feature level. The mesh signature is made here
    /// rather than beside the others because it cannot exist without mesh support.
    private void DetectExtensionSupport()
    {
        D3D12_FEATURE_DATA_D3D12_OPTIONS7 options7 = default;
        if (m_device->CheckFeatureSupport(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS7,
            &options7, (uint)sizeof(D3D12_FEATURE_DATA_D3D12_OPTIONS7)).Succeeded
            && (options7.MeshShaderTier
                != D3D12_MESH_SHADER_TIER.D3D12_MESH_SHADER_TIER_NOT_SUPPORTED))
        {
            MeshEnabled = true;

            D3D12_INDIRECT_ARGUMENT_DESC argDesc = default;
            argDesc.Type =
                D3D12_INDIRECT_ARGUMENT_TYPE.D3D12_INDIRECT_ARGUMENT_TYPE_DISPATCH_MESH;

            D3D12_COMMAND_SIGNATURE_DESC sigDesc = default;

            // D3D12_DISPATCH_MESH_ARGUMENTS: three uint32.
            sigDesc.ByteStride = 12;
            sigDesc.NumArgumentDescs = 1;
            sigDesc.pArgumentDescs = &argDesc;
            sigDesc.NodeMask = 0;

            Guid iid = ID3D12CommandSignature.IID_Guid;
            fixed (ID3D12CommandSignature** sig = &m_dispatchMeshSignature)
            {
                _ = m_device->CreateCommandSignature(&sigDesc, null, &iid, (void**)sig);
            }
        }

        D3D12_FEATURE_DATA_D3D12_OPTIONS5 options5 = default;
        if (m_device->CheckFeatureSupport(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS5,
            &options5, (uint)sizeof(D3D12_FEATURE_DATA_D3D12_OPTIONS5)).Succeeded
            && (options5.RaytracingTier
                != D3D12_RAYTRACING_TIER.D3D12_RAYTRACING_TIER_NOT_SUPPORTED))
        {
            RtEnabled = true;
        }
    }

    /// D3D12 has no device wide sample count mask: the only query is per format, where zero
    /// quality levels means unsupported. The engine's MSAA scene pass binds a whole MRT set at
    /// ONE count, so a count counts as supported only when EVERY attachment format the pass
    /// uses supports it, which is the same colour-and-depth-agree rule the Vulkan device
    /// applies to its two bitmasks.
    private bool SampleCountSupported(uint count)
    {
        if (count <= 1)
        {
            return true;
        }

        if ((count != 2) && (count != 4))
        {
            // The engine ceiling is 4x, and only powers of two.
            return false;
        }

        // The formats the pipeline allocates at the pass sample count: depth, the HDR colour
        // target, and the G-buffer aux targets.
        ReadOnlySpan<DXGI_FORMAT> passFormats =
        [
            // The default depth format.
            DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT,

            // HDR colour.
            DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT,

            // G-buffer normal and velocity.
            DXGI_FORMAT.DXGI_FORMAT_R16G16_FLOAT,

            // G-buffer material.
            DXGI_FORMAT.DXGI_FORMAT_R8G8_UNORM,

            // G-buffer albedo.
            DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,

            // The default colour format, non HDR path.
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        ];

        foreach (DXGI_FORMAT fmt in passFormats)
        {
            D3D12_FEATURE_DATA_MULTISAMPLE_QUALITY_LEVELS q = default;
            q.Format = fmt;
            q.SampleCount = count;
            q.Flags = D3D12_MULTISAMPLE_QUALITY_LEVEL_FLAGS
                .D3D12_MULTISAMPLE_QUALITY_LEVELS_FLAG_NONE;

            if (m_device->CheckFeatureSupport(
                D3D12_FEATURE.D3D12_FEATURE_MULTISAMPLE_QUALITY_LEVELS, &q,
                (uint)sizeof(D3D12_FEATURE_DATA_MULTISAMPLE_QUALITY_LEVELS)).Failed
                || (q.NumQualityLevels == 0))
            {
                return false;
            }
        }

        return true;
    }

    /// A debug name, visible in PIX and the graphics debuggers. Any ID3D12Object takes one.
    ///
    /// A C# string is UTF-16 already, which is what SetName wants, so the pin is the whole of
    /// it where the Beef widened a character at a time.
    private static void SetDebugName(ID3D12Object* obj, string? name)
    {
        if ((obj == null) || string.IsNullOrEmpty(name))
        {
            return;
        }

        fixed (char* wide = name)
        {
            obj->SetName(wide);
        }
    }
}
