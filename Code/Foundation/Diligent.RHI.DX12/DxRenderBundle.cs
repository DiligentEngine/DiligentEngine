using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// A recorded bundle: its command list, and the allocator behind it.
///
/// The ALLOCATOR is held alongside the list because a command allocator must outlive every
/// execution of what was recorded into it. Releasing it when recording finished would free the
/// memory the bundle's commands live in.
///
/// The root signature and pipeline state are remembered because D3D12 requires the PARENT list
/// to have both set before ExecuteBundle; a bundle does not carry its own.
internal sealed unsafe class DxRenderBundle : IRenderBundle
{
    /// Owned.
    private ID3D12GraphicsCommandList* m_list;

    /// Owned, outlives execution.
    private ID3D12CommandAllocator* m_alloc;

    /// What it recorded, counted each time it is executed.
    public RecordedCounts Counts;

    public DxRenderBundle(ID3D12GraphicsCommandList* list, ID3D12CommandAllocator* alloc,
        ID3D12RootSignature* rootSig = null, ID3D12PipelineState* pso = null)
    {
        m_list = list;
        m_alloc = alloc;
        RootSig = rootSig;
        Pso = pso;
    }

    public ID3D12GraphicsCommandList* Handle => m_list;

    /// NOT owned, the layout's.
    public ID3D12RootSignature* RootSig { get; }

    /// NOT owned, the pipeline's.
    public ID3D12PipelineState* Pso { get; }

    public void Cleanup()
    {
        if (m_list != null)
        {
            _ = m_list->Release();
            m_list = null;
        }

        if (m_alloc != null)
        {
            _ = m_alloc->Release();
            m_alloc = null;
        }
    }
}
