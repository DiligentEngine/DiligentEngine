using Diligent.RHI;

namespace Diligent.VG.Renderer;

/// The textures a unified draw's bind group names, and the frame slot whose buffers it does.
internal readonly record struct UnifiedGroupKey(
    int Frame,
    TextureViewHandle Slot0,
    TextureViewHandle Slot1,
    TextureViewHandle Slot2,
    TextureViewHandle Slot3);

internal struct UnifiedGroup
{
    public BindGroupHandle Group;

    /// The Prepare count when a draw last bound it.
    public ulong LastUsed;
}
