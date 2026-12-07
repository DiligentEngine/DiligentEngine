using System;
using System.Threading;
using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// The runtime product: a live GPU texture, its default view, and its sampler.
///
/// What a material or a renderer binds. It owns the three handles and destroys them through the
/// device it was built on.
///
/// IDisposable where the Beef had a destructor: the resource handle disposes what a factory built
/// when it is replaced or released, which is the contract IResourceFactory states.
public sealed class Texture : IDisposable
{
    private static long s_nextUid;

    private IDevice? m_device;
    private TextureHandle m_texture;
    private TextureViewHandle m_view;
    private SamplerHandle m_sampler;

    private uint m_width;
    private uint m_height;
    private TextureFormat m_format = TextureFormat.RGBA8Unorm;
    private bool m_isCube;
    private ulong m_uid;

    /// The device its GPU objects are on; null before Adopt.
    public IDevice? Device => m_device;

    /// A monotonic identity, minted per adoption.
    ///
    /// A cache or a dirty check keys on THIS, never on the reference: a reload frees the old
    /// product and the allocator can hand the new one the same address, at which point a pointer
    /// keyed cache quietly serves the dead texture.
    public ulong Uid => m_uid;

    /// True when the default view is a cube, so a consumer knows it can sample it as one.
    public bool IsCube => m_isCube;

    public TextureHandle GpuTexture => m_texture;

    /// The default sampled view, spanning every mip and layer.
    public TextureViewHandle View => m_view;

    public SamplerHandle Sampler => m_sampler;

    public uint Width => m_width;

    public uint Height => m_height;

    public TextureFormat Format => m_format;

    /// Takes ownership of the three handles. The DEVICE is borrowed and must outlive this.
    public void Adopt(IDevice device, TextureHandle texture, TextureViewHandle view,
        SamplerHandle sampler, uint width, uint height, TextureFormat format, bool isCube = false)
    {
        m_device = device;
        m_texture = texture;
        m_view = view;
        m_sampler = sampler;
        m_width = width;
        m_height = height;
        m_format = format;
        m_isCube = isCube;
        m_uid = (ulong)Interlocked.Increment(ref s_nextUid);
    }

    public void Dispose()
    {
        if (m_device == null)
        {
            return;
        }

        // The view first: it refers to the texture, and a backend that validates would object to
        // outliving it.
        if (m_view.IsValid)
        {
            m_device.DestroyTextureView(ref m_view);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_texture.IsValid)
        {
            m_device.DestroyTexture(ref m_texture);
        }

        m_device = null;
    }
}
