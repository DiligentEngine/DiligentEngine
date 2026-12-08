using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// The fullscreen draw D3D12 has no blit for, and the two operations built on it.
internal sealed unsafe partial class DxCommandEncoder
{
    /// The two shader resource states a blit source goes to, as one value.
    private const D3D12_RESOURCE_STATES SrvState =
        D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE
            | D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;

    public void Blit(TextureHandle src, TextureHandle dst)
    {
        DxTexture? dxSrc = DxTables.LookUp(m_device.Tables, src);
        DxTexture? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((dxSrc == null) || (dxDst == null))
        {
            return;
        }

        DXGI_FORMAT dxgiFormat = DxConversions.ToDxgiFormat(dxDst.Desc.Format);

        // The caller has both in copy states; a draw needs them shader readable and render
        // targetable, so they go there and straight back.
        D3D12_RESOURCE_BARRIER* barriers = stackalloc D3D12_RESOURCE_BARRIER[2];
        barriers[0] = default;
        barriers[1] = default;

        barriers[0].Type =
            D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        barriers[0].Anonymous.Transition.pResource = dxSrc.Handle;
        barriers[0].Anonymous.Transition.Subresource =
            PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
        barriers[0].Anonymous.Transition.StateBefore =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE;
        barriers[0].Anonymous.Transition.StateAfter = SrvState;

        barriers[1].Type =
            D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        barriers[1].Anonymous.Transition.pResource = dxDst.Handle;
        barriers[1].Anonymous.Transition.Subresource =
            PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
        barriers[1].Anonymous.Transition.StateBefore =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST;
        barriers[1].Anonymous.Transition.StateAfter =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;

        m_cmdList->ResourceBarrier(2, barriers);

        BlitSubresource(dxSrc, 0, dxDst, 0, dxDst.Desc.Width, dxDst.Desc.Height, dxgiFormat);

        barriers[0].Anonymous.Transition.StateBefore = SrvState;
        barriers[0].Anonymous.Transition.StateAfter =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE;
        barriers[1].Anonymous.Transition.StateBefore =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
        barriers[1].Anonymous.Transition.StateAfter =
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST;
        m_cmdList->ResourceBarrier(2, barriers);
    }

    /// Each mip drawn from the one above it.
    ///
    /// Every transition is taken from what the TRACKER says the subresource is actually in, and
    /// recorded back. Hardcoding a before state and never telling the tracker left the resource
    /// in copy source after a GenerateMipmaps while the tracker still believed common, which is
    /// what the upload path leaves it in; the next barrier then declared the wrong before state
    /// and the debug layer rejected it once per mip.
    ///
    /// This walks LAYER ZERO only, because the blit addresses a single mip, so an array or cube
    /// texture still gets only its first slice's chain built.
    public void GenerateMipmaps(TextureHandle texture)
    {
        DxTexture? dxTex = DxTables.LookUp(m_device.Tables, texture);
        if (dxTex == null)
        {
            return;
        }

        TextureDesc d = dxTex.Desc;
        if (d.MipLevelCount <= 1)
        {
            return;
        }

        DXGI_FORMAT dxgiFormat = DxConversions.ToDxgiFormat(d.Format);

        for (uint mip = 1; mip < d.MipLevelCount; mip++)
        {
            uint dstWidth = System.Math.Max(1, d.Width >> (int)mip);
            uint dstHeight = System.Math.Max(1, d.Height >> (int)mip);

            // No restore per mip: mip N stays shader readable and is read again as the source
            // for N plus one, so the only transitions left are the ones that change something.
            Transition(mip - 1, SrvState);
            Transition(mip, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET);
            BlitSubresource(dxTex, mip - 1, dxTex, mip, dstWidth, dstHeight, dxgiFormat);
        }

        // Settle the WHOLE resource, not just the mips walked above: on an array or cube
        // texture the loop touches only the first slice, so settling those alone would leave
        // the tracker permanently non uniform and every later reader of the single state stale.
        DxTexture.TransitionWhole(m_cmdList, dxTex,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON);

        void Transition(uint mip, D3D12_RESOURCE_STATES after)
        {
            D3D12_RESOURCE_STATES before = dxTex.GetSubresourceState(mip, 0);
            if (before == after)
            {
                return;
            }

            D3D12_RESOURCE_BARRIER b = default;
            b.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            b.Anonymous.Transition.pResource = dxTex.Handle;
            b.Anonymous.Transition.Subresource = mip;
            b.Anonymous.Transition.StateBefore = before;
            b.Anonymous.Transition.StateAfter = after;
            m_cmdList->ResourceBarrier(1, &b);
            dxTex.SetSubresourceState(mip, 1, 0, 1, after);
        }
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
        DxTexture? dxSrc = DxTables.LookUp(m_device.Tables, src);
        DxTexture? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((dxSrc == null) || (dxDst == null))
        {
            return;
        }

        // Barrier from the TRACKED state and record the result. Hardcoding copy source and
        // copy destination here desynced the tracker the moment a resolve target was used any
        // other way, an MSAA colour target resting in RENDER_TARGET rather than COPY_SOURCE.
        // Go through the whole texture helper rather than reading the current state directly:
        // that is only valid while the texture is uniform, and reading it in per subresource
        // mode reintroduces the very divergence this is fixing.
        DxTexture.TransitionWhole(m_cmdList, dxSrc,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_SOURCE);
        DxTexture.TransitionWhole(m_cmdList, dxDst,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_DEST);

        m_cmdList->ResolveSubresource(dxDst.Handle, 0, dxSrc.Handle, 0,
            DxConversions.ToDxgiFormat(dxDst.Desc.Format));

        DxTexture.TransitionWhole(m_cmdList, dxSrc,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON);
        DxTexture.TransitionWhole(m_cmdList, dxDst,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON);
    }

    /// One subresource through the device's fullscreen triangle pipeline.
    ///
    /// Expects the source subresource already in a shader resource state and the destination in
    /// render target. Both descriptors are TEMPORARY: the render target view comes from the
    /// device's RTV heap and goes back at the end, and the shader resource view is written into
    /// the CPU heap, staged into the shader visible one, and its CPU slot freed at once.
    private void BlitSubresource(DxTexture srcTex, uint srcMip, DxTexture dstTex, uint dstMip,
        uint dstWidth, uint dstHeight, DXGI_FORMAT dxgiFormat)
    {
        ID3D12RootSignature* blitRootSig = m_device.BlitRootSignature;
        if (blitRootSig == null)
        {
            return;
        }

        ID3D12PipelineState* blitPso = m_device.GetOrCreateBlitPSO(dxgiFormat);
        if (blitPso == null)
        {
            return;
        }

        D3D12_CPU_DESCRIPTOR_HANDLE rtvHandle = m_device.RtvHeap.Allocate();
        if (rtvHandle.ptr == 0)
        {
            // No heap page could be made: this mip is not blitted.
            return;
        }

        D3D12_RENDER_TARGET_VIEW_DESC rtvDesc = default;
        rtvDesc.Format = dxgiFormat;
        rtvDesc.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2D;
        rtvDesc.Texture2D.MipSlice = dstMip;
        m_device.Handle->CreateRenderTargetView(dstTex.Handle, &rtvDesc, rtvHandle);

        int tempSrvOff = m_device.CpuSrvHeap.Allocate(1);
        if (tempSrvOff < 0)
        {
            m_device.RtvHeap.Free(rtvHandle);
            return;
        }

        D3D12_CPU_DESCRIPTOR_HANDLE tempCpuHandle =
            m_device.CpuSrvHeap.GetCpuHandle((uint)tempSrvOff);
        D3D12_SHADER_RESOURCE_VIEW_DESC srvDesc = default;
        srvDesc.Format = dxgiFormat;
        srvDesc.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2D;
        srvDesc.Shader4ComponentMapping = PInvoke.D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
        srvDesc.Texture2D.MostDetailedMip = srcMip;
        srvDesc.Texture2D.MipLevels = 1;
        m_device.Handle->CreateShaderResourceView(srcTex.Handle, &srvDesc, tempCpuHandle);

        int stagedOff = m_pool.SrvStaging.CopyFrom((uint)tempSrvOff, 1);
        m_device.CpuSrvHeap.Free((uint)tempSrvOff, 1);
        if (stagedOff < 0)
        {
            m_device.RtvHeap.Free(rtvHandle);
            return;
        }

        D3D12_GPU_DESCRIPTOR_HANDLE srvGpuHandle =
            m_device.GpuSrvHeap.GetGpuHandle((uint)stagedOff);
        EnsureDescriptorHeaps();

        m_cmdList->SetGraphicsRootSignature(blitRootSig);
        m_cmdList->SetPipelineState(blitPso);
        m_cmdList->SetGraphicsRootDescriptorTable(0, srvGpuHandle);

        D3D12_CPU_DESCRIPTOR_HANDLE rtv = rtvHandle;
        m_cmdList->OMSetRenderTargets(1, &rtv, false, null);

        D3D12_VIEWPORT vp = default;
        vp.Width = dstWidth;
        vp.Height = dstHeight;
        vp.MaxDepth = 1.0f;
        m_cmdList->RSSetViewports(1, &vp);

        RECT sc = default;
        sc.right = (int)dstWidth;
        sc.bottom = (int)dstHeight;
        m_cmdList->RSSetScissorRects(1, &sc);

        // Three vertices and no buffers: the vertex shader builds the triangle from its id.
        m_cmdList->IASetPrimitiveTopology(
            D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        m_cmdList->DrawInstanced(3, 1, 0, 0);

        m_device.RtvHeap.Free(rtvHandle);
    }
}
