using Diligent.RHI;

namespace Diligent.RenderGraph;

/// A GPU object waiting to be destroyed.
///
/// A resource the frame just finished with may still be referenced by commands that are in
/// flight, so it is destroyed a whole buffering cycle later rather than now.
public struct DeferredDeletion
{
    public TextureHandle Texture = TextureHandle.Invalid;
    public TextureViewHandle View = TextureViewHandle.Invalid;

    /// A second view of the same texture, which is the depth only one.
    public TextureViewHandle SecondView = TextureViewHandle.Invalid;
    public BufferHandle Buffer = BufferHandle.Invalid;

    public DeferredDeletion()
    {
    }

    public void Execute(IDevice? device)
    {
        if (device == null)
        {
            return;
        }

        if (SecondView.IsValid)
        {
            device.DestroyTextureView(ref SecondView);
        }

        if (View.IsValid)
        {
            device.DestroyTextureView(ref View);
        }

        if (Texture.IsValid)
        {
            device.DestroyTexture(ref Texture);
        }

        if (Buffer.IsValid)
        {
            device.DestroyBuffer(ref Buffer);
        }
    }
}
