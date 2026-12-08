using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.System.Com;

namespace Diligent.RHI.DX12;

/// The DXGI swap chain and the back buffers it hands out.
///
/// The swap chain itself is created NON SRGB even when the RHI format is an sRGB one: a flip
/// model swap chain refuses an sRGB back buffer format, and the conversion is done by the
/// render target VIEW instead. That is what StripSrgb is for, and why Resize has to strip it
/// again rather than reuse the stored format directly.
///
/// The textures and views wrapping the back buffers are OWNED here and rebuilt on every resize,
/// because ResizeBuffers invalidates every outstanding reference to them.
internal sealed unsafe class DxSwapChain : ISwapChain
{
    private readonly List<DxTexture> m_textures = [];

    private readonly List<DxTextureView> m_views = [];

    private readonly List<DxTextureView> m_alternateViews = [];

    /// The back buffers' handles: in the device's tables while the chain holds them, taken back
    /// out (not retired) as it lets them go, since they are the chain's own.
    private readonly List<TextureHandle> m_textureHandles = [];

    private readonly List<TextureViewHandle> m_viewHandles = [];

    private readonly List<TextureViewHandle> m_alternateViewHandles = [];

    /// Owned, released in Cleanup.
    private IDXGISwapChain3* m_swapChain;

    /// NOT owned.
    private ID3D12Device* m_d3dDevice;

    /// None owned, all the device's.
    private DxDescriptorHeapAllocator? m_srvHeap;

    private DxDescriptorHeapAllocator? m_rtvHeap;

    private DxDescriptorHeapAllocator? m_dsvHeap;

    /// DXGI_SWAP_CHAIN_DESC1.Flags at creation.
    private uint m_swapChainFlags;

    private PresentMode m_presentMode = PresentMode.Fifo;

    /// The device's tables, BORROWED; set before Initialize.
    public DxTables? Tables { get; set; }

    public TextureFormat Format { get; private set; } = TextureFormat.RGBA8UnormSrgb;

    public uint Width { get; private set; }

    public uint Height { get; private set; }

    public uint BufferCount { get; private set; } = 2;

    public uint CurrentImageIndex { get; private set; }

    public TextureHandle CurrentTexture => (CurrentImageIndex < m_textureHandles.Count)
        ? m_textureHandles[(int)CurrentImageIndex]
        : TextureHandle.Invalid;

    public TextureViewHandle CurrentTextureView => (CurrentImageIndex < m_viewHandles.Count)
        ? m_viewHandles[(int)CurrentImageIndex]
        : TextureViewHandle.Invalid;

    /// The honoured alternate view format.
    public TextureFormat AlternateViewFormat { get; private set; } = TextureFormat.Undefined;

    /// A desktop window is presented as it stands.
    public ContentRotation PreRotation => ContentRotation.None;

    public TextureViewHandle CurrentAlternateTextureView =>
        (CurrentImageIndex < m_alternateViewHandles.Count)
            ? m_alternateViewHandles[(int)CurrentImageIndex]
            : TextureViewHandle.Invalid;

    public Result Initialize(ID3D12Device* device, IDXGIFactory4* factory,
        ID3D12CommandQueue* gfxQueue, DxSurface surface, SwapChainDesc d,
        DxDescriptorHeapAllocator srvHeap, DxDescriptorHeapAllocator rtvHeap,
        DxDescriptorHeapAllocator dsvHeap)
    {
        ArgumentNullException.ThrowIfNull(surface);

        m_d3dDevice = device;
        Format = d.Format;

        // Flip-model buffers are created without sRGB (StripSrgb) and viewed with it, so a view
        // in either twin is always valid: an asked-for twin is honoured.
        AlternateViewFormat = ((d.AlternateViewFormat != TextureFormat.Undefined)
            && (d.AlternateViewFormat == TextureFormats.SrgbTwin(d.Format)))
                ? d.AlternateViewFormat
                : TextureFormat.Undefined;

        Width = d.Width;
        Height = d.Height;
        BufferCount = d.BufferCount;
        m_presentMode = d.PresentMode;
        m_srvHeap = srvHeap;
        m_rtvHeap = rtvHeap;
        m_dsvHeap = dsvHeap;

        DXGI_FORMAT swapFmt = DxConversions.StripSrgb(DxConversions.ToDxgiFormat(d.Format));

        DXGI_SWAP_CHAIN_DESC1 sd = default;
        sd.Width = d.Width;
        sd.Height = d.Height;
        sd.Format = swapFmt;
        sd.SampleDesc.Count = 1;
        sd.SampleDesc.Quality = 0;
        sd.BufferUsage = DXGI_USAGE.DXGI_USAGE_RENDER_TARGET_OUTPUT;
        sd.BufferCount = d.BufferCount;
        sd.Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH;
        sd.SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_DISCARD;
        sd.AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_UNSPECIFIED;

        // Tearing has to be asked for at CREATION, not just at present.
        if (d.PresentMode == PresentMode.Immediate)
        {
            sd.Flags = DXGI_SWAP_CHAIN_FLAG.DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING;
        }

        // ResizeBuffers must be given them again.
        m_swapChainFlags = (uint)sd.Flags;

        IDXGISwapChain1* sc1 = null;
        HRESULT hr = factory->CreateSwapChainForHwnd((IUnknown*)gfxQueue, surface.Handle, &sd,
            null, null, &sc1);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxSwapChain: CreateSwapChainForHwnd failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        try
        {
            // DXGI's own alt-enter handling fights the shell's, so it is switched off.
            _ = factory->MakeWindowAssociation(surface.Handle, DXGI_MWA_FLAGS.DXGI_MWA_NO_ALT_ENTER);

            IDXGISwapChain3* sc3 = null;
            Guid iid = IDXGISwapChain3.IID_Guid;
            if (sc1->QueryInterface(&iid, (void**)&sc3).Failed)
            {
                return ErrorCode.Unknown;
            }

            m_swapChain = sc3;
        }
        finally
        {
            _ = sc1->Release();
        }

        if (AcquireBackBuffers().IsError)
        {
            return ErrorCode.Unknown;
        }

        CurrentImageIndex = m_swapChain->GetCurrentBackBufferIndex();
        return Result.Ok;
    }

    public Result AcquireNextImage()
    {
        // DXGI has no acquire: the index is simply asked for.
        CurrentImageIndex = m_swapChain->GetCurrentBackBufferIndex();
        return Result.Ok;
    }

    public Result Present(IQueue queue)
    {
        // The queue is not named here. DXGI presents against the queue the swap chain was
        // created with, unlike Vulkan where the present queue is given per call.
        uint syncInterval = 1;
        DXGI_PRESENT flags = 0;

        switch (m_presentMode)
        {
            case PresentMode.Immediate:
                syncInterval = 0;
                flags = DXGI_PRESENT.DXGI_PRESENT_ALLOW_TEARING;
                break;

            case PresentMode.Mailbox:
                syncInterval = 0;
                break;

            case PresentMode.Fifo:
            case PresentMode.FifoRelaxed:
            default:
                syncInterval = 1;
                break;
        }

        return m_swapChain->Present(syncInterval, flags).Succeeded ? Result.Ok
            : ErrorCode.Unknown;
    }

    public Result Resize(uint width, uint height)
    {
        if ((width == 0) || (height == 0))
        {
            return Result.Ok;
        }

        Width = width;
        Height = height;

        // Every outstanding reference to a back buffer has to be gone before ResizeBuffers, or
        // it fails.
        ReleaseBackBuffers();

        // The flags it was made with: given 0, a tearing swap chain loses ALLOW_TEARING, and
        // its next Present with DXGI_PRESENT_ALLOW_TEARING fails.
        if (m_swapChain->ResizeBuffers(BufferCount, width, height,
            DxConversions.StripSrgb(DxConversions.ToDxgiFormat(Format)),
            m_swapChainFlags).Failed)
        {
            return ErrorCode.Unknown;
        }

        if (AcquireBackBuffers().IsError)
        {
            return ErrorCode.Unknown;
        }

        CurrentImageIndex = m_swapChain->GetCurrentBackBufferIndex();
        return Result.Ok;
    }

    public void Cleanup()
    {
        ReleaseBackBuffers();

        if (m_swapChain != null)
        {
            _ = m_swapChain->Release();
            m_swapChain = null;
        }
    }

    private Result AcquireBackBuffers()
    {
        if (Tables == null)
        {
            return ErrorCode.Unknown;
        }

        for (uint i = 0; i < BufferCount; i++)
        {
            ID3D12Resource* resource = null;
            Guid iid = ID3D12Resource.IID_Guid;
            if (m_swapChain->GetBuffer(i, &iid, (void**)&resource).Failed)
            {
                return ErrorCode.Unknown;
            }

            DxTexture tex = new DxTexture();
            TextureDesc td = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = Format,
                Width = Width,
                Height = Height,
                ArrayLayerCount = 1,
                MipLevelCount = 1,
                SampleCount = 1,
                Usage = TextureUsage.RenderTarget,
                AlternateViewFormat = AlternateViewFormat,
            };

            tex.InitializeFromExisting(resource, td);

            // InitializeFromExisting took its own reference, so this one goes.
            _ = resource->Release();
            m_textures.Add(tex);

            TextureHandle textureHandle = Tables.Textures.Add(tex, "swap chain image");
            m_textureHandles.Add(textureHandle);

            DxTextureView view = new DxTextureView();
            TextureViewDesc vd = new TextureViewDesc
            {
                Format = Format,
                Dimension = TextureViewDimension.Texture2D,
                MipLevelCount = 1,
                ArrayLayerCount = 1,
            };

            _ = view.Initialize(m_d3dDevice, tex, textureHandle, vd, m_srvHeap!, m_rtvHeap!,
                m_dsvHeap!);
            m_views.Add(view);
            m_viewHandles.Add(Tables.Views.Add(view, "swap chain image/view"));

            if (AlternateViewFormat != TextureFormat.Undefined)
            {
                DxTextureView alternate = new DxTextureView();
                TextureViewDesc ad = vd;
                ad.Format = AlternateViewFormat;
                _ = alternate.Initialize(m_d3dDevice, tex, textureHandle, ad, m_srvHeap!,
                    m_rtvHeap!, m_dsvHeap!);
                m_alternateViews.Add(alternate);
                m_alternateViewHandles.Add(
                    Tables.Views.Add(alternate, "swap chain image/alternate view"));
            }
        }

        return Result.Ok;
    }

    private void ReleaseBackBuffers()
    {
        // Out of the device's tables first: the handles go stale, the objects are freed here.
        if (Tables != null)
        {
            for (int i = 0; i < m_viewHandles.Count; i++)
            {
                TextureViewHandle handle = m_viewHandles[i];
                _ = Tables.Views.Remove(ref handle);
            }

            for (int i = 0; i < m_alternateViewHandles.Count; i++)
            {
                TextureViewHandle handle = m_alternateViewHandles[i];
                _ = Tables.Views.Remove(ref handle);
            }

            for (int i = 0; i < m_textureHandles.Count; i++)
            {
                TextureHandle handle = m_textureHandles[i];
                _ = Tables.Textures.Remove(ref handle);
            }
        }

        m_viewHandles.Clear();
        m_alternateViewHandles.Clear();
        m_textureHandles.Clear();

        // Views first: each holds descriptor slots cut against its texture.
        foreach (DxTextureView v in m_views)
        {
            v.Cleanup();
        }

        m_views.Clear();

        foreach (DxTextureView v in m_alternateViews)
        {
            v.Cleanup();
        }

        m_alternateViews.Clear();

        foreach (DxTexture t in m_textures)
        {
            t.Cleanup();
        }

        m_textures.Clear();
    }
}
