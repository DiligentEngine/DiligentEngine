using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Null;

namespace Diligent.RenderGraph.Tests;

/// A Null backend device and the textures made on it, torn down together.
///
/// The Beef stood a backend and a device up per case with `defer delete`; this is the same thing
/// with a `using`, and it also remembers the textures so each case does not unwind them by hand.
internal sealed class NullDevice : IDisposable
{
    private readonly List<TextureHandle> m_textures = [];
    private readonly List<TextureViewHandle> m_views = [];
    private IBackend? m_backend;

    public NullDevice()
    {
        IBackend backend = NullRhi.CreateBackend();
        m_backend = backend;
        Device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
    }

    public IDevice Device { get; }

    public TextureHandle MakeTexture(uint width, uint height, string label) =>
        MakeTexture(width, height, label, 1, 1);

    public TextureHandle MakeTexture(uint width, uint height, string label, uint mips,
        uint layers)
    {
        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, width, height);
        desc.Label = label;
        desc.MipLevelCount = mips;
        desc.ArrayLayerCount = layers;

        TextureHandle texture = Device.CreateTexture(desc).Value;
        m_textures.Add(texture);
        return texture;
    }

    public TextureViewHandle MakeView(TextureHandle texture, string label)
    {
        TextureViewDesc desc = new TextureViewDesc();
        desc.Label = label;
        TextureViewHandle view = Device.CreateTextureView(texture, desc).Value;
        m_views.Add(view);
        return view;
    }

    public void Dispose()
    {
        for (int i = 0; i < m_views.Count; i++)
        {
            TextureViewHandle view = m_views[i];
            Device.DestroyTextureView(ref view);
        }

        m_views.Clear();
        for (int i = 0; i < m_textures.Count; i++)
        {
            TextureHandle texture = m_textures[i];
            Device.DestroyTexture(ref texture);
        }

        m_textures.Clear();
        Device.Destroy();
        if (m_backend != null)
        {
            m_backend.Destroy();
            m_backend = null;
        }
    }
}
