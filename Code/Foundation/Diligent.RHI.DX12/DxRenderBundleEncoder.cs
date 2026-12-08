using System;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Records draws into a BUNDLE, by delegating to a render pass encoder pointed at the bundle's
/// own command list.
///
/// A bundle is a small pre recorded command list a pass can replay, so the recording surface is
/// the same one a pass uses; only the list underneath differs. That is why this holds a render
/// pass encoder rather than duplicating every draw method's body.
///
/// It owns the list, the allocator and the bundle it finishes. The bundle takes its OWN
/// references to the first two, because it outlives nothing but is destroyed separately.
internal sealed unsafe class DxRenderBundleEncoder : IRenderBundleEncoder
{
    private readonly DxRenderPassEncoder m_rec;

    /// Owned.
    private ID3D12GraphicsCommandList* m_list;

    /// Owned.
    private ID3D12CommandAllocator* m_alloc;

    /// Owned once finished.
    private DxRenderBundle? m_bundle;

    /// What it recorded; its recorder counts nothing, a bundle's context carrying no counters.
    private RecordedCounts m_recorded;

    public DxRenderBundleEncoder(DxRenderPassContext ctx, ID3D12GraphicsCommandList* list,
        ID3D12CommandAllocator* alloc)
    {
        m_list = list;
        m_alloc = alloc;

        m_rec = new DxRenderPassEncoder(ctx);

        // An empty description: a bundle has no attachments, this only resets the pipeline
        // tracking the recorder keeps.
        m_rec.Begin(new RenderPassDesc());
    }

    public void SetPipeline(RenderPipelineHandle p)
    {
        m_recorded.PipelineBinds++;
        m_rec.SetPipeline(p);
    }

    public void SetBindGroup(uint i, BindGroupHandle g, ReadOnlySpan<uint> d = default)
    {
        m_recorded.BindGroupBinds++;
        m_rec.SetBindGroup(i, g, d);
    }

    public void SetPushConstants(ShaderStage s, uint o, uint sz, void* d) =>
        m_rec.SetPushConstants(s, o, sz, d);

    public void SetVertexBuffer(uint slot, BufferHandle b, ulong o = 0) =>
        m_rec.SetVertexBuffer(slot, b, o);

    public void SetIndexBuffer(BufferHandle b, IndexFormat f, ulong o = 0) =>
        m_rec.SetIndexBuffer(b, f, o);

    public void Draw(uint v, uint inst = 1, uint fv = 0, uint fi = 0)
    {
        m_recorded.Draws++;
        m_rec.Draw(v, inst, fv, fi);
    }

    public void DrawIndexed(uint ic, uint inst = 1, uint fi = 0, int bv = 0, uint finst = 0)
    {
        m_recorded.Draws++;
        m_rec.DrawIndexed(ic, inst, fi, bv, finst);
    }

    public void DrawIndirect(BufferHandle b, ulong o, uint dc = 1, uint st = 0)
    {
        m_recorded.Draws += dc;
        m_rec.DrawIndirect(b, o, dc, st);
    }

    public void DrawIndexedIndirect(BufferHandle b, ulong o, uint dc = 1, uint st = 0)
    {
        m_recorded.Draws += dc;
        m_rec.DrawIndexedIndirect(b, o, dc, st);
    }

    /// Closes the list and hands back the bundle. Idempotent: finishing twice answers the same
    /// bundle rather than closing a closed list.
    public IRenderBundle Finish()
    {
        if (m_bundle != null)
        {
            return m_bundle;
        }

        _ = m_list->Close();

        // The bundle takes references of its own, so it and this can be destroyed in either
        // order without the other's handles going out from under it.
        _ = m_list->AddRef();
        _ = m_alloc->AddRef();

        // The root signature and pipeline state the recorder ended on, which the parent list
        // has to carry before this bundle runs.
        m_bundle = new DxRenderBundle(m_list, m_alloc, m_rec.CurrentRootSig, m_rec.CurrentPso)
        {
            Counts = m_recorded,
        };

        return m_bundle;
    }

    public void Cleanup()
    {
        if (m_bundle != null)
        {
            m_bundle.Cleanup();
            m_bundle = null;
        }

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
