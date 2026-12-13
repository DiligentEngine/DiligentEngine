using Diligent.RHI;

namespace Diligent.Samples.Sandbox;

/// One colour target per frame in flight.
///
/// ONE PER SLOT rather than one shared: frame N plus one must not render into the target whose
/// blit frame N is still reading, and a single target races on a resize.
public sealed class OffscreenTargets
{
    public const uint Slots = 3;

    private readonly TextureHandle[] m_textures =
        [TextureHandle.Invalid, TextureHandle.Invalid, TextureHandle.Invalid];

    private readonly TextureViewHandle[] m_views =
        [TextureViewHandle.Invalid, TextureViewHandle.Invalid, TextureViewHandle.Invalid];

    private readonly ResourceState[] m_states =
        [ResourceState.Undefined, ResourceState.Undefined, ResourceState.Undefined];

    private readonly uint[] m_widths = [0, 0, 0];
    private readonly uint[] m_heights = [0, 0, 0];

    public TextureHandle Texture(uint slot) => m_textures[slot];

    public TextureViewHandle View(uint slot) => m_views[slot];

    public ResourceState State(uint slot) => m_states[slot];

    public void SetState(uint slot, ResourceState state) => m_states[slot] = state;

    /// Creates or resizes one slot. Each tracks its own size, so a resize recreates each slot
    /// lazily as it comes round again rather than all of them at once.
    public bool Ensure(IDevice device, TextureFormat format, uint width, uint height, uint slot)
    {
        System.ArgumentNullException.ThrowIfNull(device);

        if (m_textures[slot].IsValid && (m_widths[slot] == width)
            && (m_heights[slot] == height))
        {
            return true;
        }

        device.WaitIdle();
        DestroySlot(device, slot);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = width,
            Height = height,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled | TextureUsage.CopySrc,
            Label = "sandbox.offscreen",
        };
        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        m_textures[slot] = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = format,
        };
        if (!device.CreateTextureView(texture, viewDesc).TryGetValue(
            out TextureViewHandle view))
        {
            DestroySlot(device, slot);
            return false;
        }

        m_views[slot] = view;

        m_widths[slot] = width;
        m_heights[slot] = height;
        m_states[slot] = ResourceState.Undefined;
        return true;
    }

    /// The GPU has to be idle first, which is the caller's job on shutdown.
    public void Release(IDevice? device)
    {
        if (device == null)
        {
            return;
        }

        for (uint slot = 0; slot < Slots; ++slot)
        {
            DestroySlot(device, slot);
        }
    }

    private void DestroySlot(IDevice device, uint slot)
    {
        if (m_views[slot].IsValid)
        {
            device.DestroyTextureView(ref m_views[slot]);
        }

        if (m_textures[slot].IsValid)
        {
            device.DestroyTexture(ref m_textures[slot]);
        }

        m_widths[slot] = 0;
        m_heights[slot] = 0;
    }
}
