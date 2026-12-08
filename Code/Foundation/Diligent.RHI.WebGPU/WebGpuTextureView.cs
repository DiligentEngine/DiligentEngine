using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A view onto a texture: which mips, which layers, read as which format.
public sealed unsafe class WebGpuTextureView : ITextureView
{
    private WGPUTextureView* m_handle;
    private TextureViewDesc m_desc;

    /// By handle: a view outlives its texture's destroy without pointing at freed memory. What
    /// the texture was created with is kept beside it, for a pass that sizes itself from it.
    private TextureHandle m_texture;
    private TextureDesc m_textureDesc;

    /// The device's Describe answers this, BY VALUE where Beef handed out a pointer into the
    /// object.
    public TextureViewDesc Desc => m_desc;

    public TextureHandle Texture => m_texture;

    public TextureDesc TextureDesc => m_textureDesc;

    public WGPUTextureView* Handle => m_handle;

    public Result Initialize(WGPUTexture* texture, TextureHandle owner, TextureDesc ownerDesc,
        TextureViewDesc desc)
    {
        m_desc = desc;
        m_texture = owner;
        m_textureDesc = ownerDesc;

        // A 1D array has no WebGPU spelling, so it fails here rather than silently becoming
        // something else.
        WGPUTextureViewDimension dimension =
            WebGpuConversions.ToWgpuTextureViewDimension(desc.Dimension);
        if (dimension == WGPUTextureViewDimension.WGPUTextureViewDimension_Undefined)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUTextureViewDescriptor wgpu = new WGPUTextureViewDescriptor
        {
            label = label.View,
            format = WebGpuConversions.ToWgpuTextureFormat(desc.Format),
            dimension = dimension,
            baseMipLevel = desc.BaseMipLevel,
            mipLevelCount = desc.MipLevelCount,
            baseArrayLayer = desc.BaseArrayLayer,
            arrayLayerCount = desc.ArrayLayerCount,
            aspect = WebGpuConversions.ToWgpuTextureAspect(desc.Aspect),
        };

        m_handle = WgpuNative.wgpuTextureCreateView(texture, &wgpu);
        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the view. Its table frees it through the device, views before the textures
    /// they are of, where Beef had a destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuTextureViewRelease(m_handle);
            m_handle = null;
        }
    }
}
