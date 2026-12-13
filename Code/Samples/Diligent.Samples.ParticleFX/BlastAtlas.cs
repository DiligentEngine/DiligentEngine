using System;
using Diligent.RHI;

namespace Diligent.Samples.ParticleFX;

/// The explosion's 4x4 flipbook, generated on the CPU and uploaded once.
///
/// Generated rather than shipped, for the same reason the renderer generates its soft dot: the
/// point is the flipbook PLAYBACK, and a file on disk would only add something to go missing.
public sealed class BlastAtlas
{
    private const uint Columns = 4;
    private const uint Rows = 4;
    private const uint FrameSize = 64;
    private const uint Width = Columns * FrameSize;
    private const uint Height = Rows * FrameSize;

    private IDevice? m_device;
    private TextureHandle m_texture = TextureHandle.Invalid;

    public BlastAtlas(IDevice? device)
    {
        m_device = device;
        if (device == null)
        {
            return;
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Width,
            Height = Height,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "particle.blastatlas",
        };
        if (!device.CreateTexture(textureDesc).TryGetValue(out m_texture))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Dimension = TextureViewDimension.Texture2D,
        };
        if (!device.CreateTextureView(m_texture, viewDesc).TryGetValue(
            out TextureViewHandle view))
        {
            return;
        }

        View = view;

        byte[] pixels = new byte[Width * Height * 4];
        Paint(pixels);

        IQueue queue = device.GetQueue(QueueType.Graphics);
        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return;
        }

        try
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = Width * 4,
                RowsPerImage = Height,
            };
            batch.WriteTexture(m_texture, pixels, layout, new Extent3D(Width, Height, 1));
            _ = batch.Submit();
        }
        finally
        {
            queue.DestroyTransferBatch(ref batch);
        }
    }

    /// The view to bind on the blast component, or invalid when the upload failed. THIS OBJECT
    /// owns the texture; Release must run while the device is still alive.
    public TextureViewHandle View { get; private set; } = TextureViewHandle.Invalid;

    /// Freed EXPLICITLY rather than by a finaliser, because the device has to outlive the
    /// texture and an application's fields are torn down in no particular order.
    public void Release()
    {
        if (m_device == null)
        {
            return;
        }

        m_device.WaitIdle();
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

    /// Sixteen frames of an expanding, dissipating fireball. The radius grows and the whole
    /// frame fades, and the sine terms break the circle so it does not read as a disc.
    private static void Paint(byte[] pixels)
    {
        for (uint frame = 0; frame < (Columns * Rows); ++frame)
        {
            uint column = frame % Columns;
            uint row = frame / Columns;
            float t = (float)frame / ((Columns * Rows) - 1);
            float radius = 0.18f + (0.85f * t);
            float fade = MathF.Pow(1.0f - t, 0.6f);

            for (uint y = 0; y < FrameSize; ++y)
            {
                for (uint x = 0; x < FrameSize; ++x)
                {
                    float nx = (((x + 0.5f) / FrameSize) * 2.0f) - 1.0f;
                    float ny = (((y + 0.5f) / FrameSize) * 2.0f) - 1.0f;

                    float distance = MathF.Sqrt((nx * nx) + (ny * ny));
                    distance += (0.11f * MathF.Sin((nx * 9.0f) + (frame * 0.8f)))
                        + (0.11f * MathF.Cos((ny * 9.0f) - (frame * 0.6f)));

                    float core = System.Math.Clamp(
                        1.0f - (distance / MathF.Max(radius, 1.0e-3f)), 0.0f, 1.0f);
                    core *= core;

                    // A white hot core grading to an orange rim: the green channel carries the
                    // grade, and the blue only lifts in the very centre.
                    float green = System.Math.Clamp(0.35f + (0.65f * core), 0.0f, 1.0f);
                    float blue = System.Math.Clamp(0.12f * core * core, 0.0f, 1.0f);
                    float alpha = core * fade;

                    int index = (int)(((((row * FrameSize) + y) * Width)
                        + ((column * FrameSize) + x)) * 4);
                    pixels[index + 0] = 255;
                    pixels[index + 1] = (byte)(green * 255.0f);
                    pixels[index + 2] = (byte)(blue * 255.0f);
                    pixels[index + 3] = (byte)(alpha * 255.0f);
                }
            }
        }
    }
}
