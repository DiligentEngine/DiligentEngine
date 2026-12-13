using Diligent.RHI;

namespace Diligent.Samples.Sandbox;

/// A checkerboard of opaque cells and fully transparent holes, uploaded once.
///
/// It exists to drive the masked material's alpha test: a colour alone would show nothing,
/// because what is being demonstrated is the DISCARD, and that needs real holes.
public sealed class CutoutTexture
{
    private const uint Size = 64;
    private const uint Cell = 8;

    private IDevice? m_device;
    private TextureHandle m_texture = TextureHandle.Invalid;

    public CutoutTexture(IDevice? device)
    {
        m_device = device;
        if (device == null)
        {
            return;
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = Size,
            Height = Size,
            Depth = 1,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "masked.cutout",
        };
        if (!device.CreateTexture(textureDesc).TryGetValue(out m_texture))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Dimension = TextureViewDimension.Texture2D,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };
        if (!device.CreateTextureView(m_texture, viewDesc).TryGetValue(
            out TextureViewHandle view))
        {
            Release();
            return;
        }

        View = view;

        byte[] pixels = new byte[Size * Size * 4];
        for (uint y = 0; y < Size; ++y)
        {
            for (uint x = 0; x < Size; ++x)
            {
                bool solid = ((((x / Cell) + (y / Cell)) & 1) == 0);
                int index = (int)(((y * Size) + x) * 4);
                pixels[index + 0] = 255;
                pixels[index + 1] = 255;
                pixels[index + 2] = 255;
                pixels[index + 3] = solid ? (byte)255 : (byte)0;
            }
        }

        IQueue queue = device.GetQueue(QueueType.Graphics);
        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return;
        }

        try
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = Size * 4,
                RowsPerImage = Size,
            };
            batch.WriteTexture(m_texture, pixels, layout, new Extent3D(Size, Size, 1));
            _ = batch.Submit();
        }
        finally
        {
            queue.DestroyTransferBatch(ref batch);
        }
    }

    /// Invalid when the upload failed, in which case the masked demo is skipped.
    public TextureViewHandle View { get; private set; } = TextureViewHandle.Invalid;

    /// EXPLICIT, because the device has to still be alive and a finaliser gives no ordering.
    public void Release()
    {
        if (m_device == null)
        {
            return;
        }

        TextureViewHandle view = View;
        if (view.IsValid)
        {
            m_device.DestroyTextureView(ref view);
            View = view;
        }

        if (m_texture.IsValid)
        {
            m_device.DestroyTexture(ref m_texture);
        }

        m_device = null;
    }
}
