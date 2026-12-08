using System;
using Diligent.RHI;

namespace Diligent.Render;

/// Finding a depth stencil format the device actually has.
public static class StencilFormatProbe
{
    /// Probes for a single sampled, stencil capable format, in the SAME candidate order the
    /// vector graphics renderer probes in: the overlay passes attach whatever this answers,
    /// and the UI only records stencil work when its own probe agrees, so the two orders have
    /// to stay in step.
    ///
    /// Undefined means no stencil support at all, which the overlay UI falls back from to
    /// tessellated fills.
    public static TextureFormat PickStencilFormat(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        TextureFormat[] candidates =
        [
            TextureFormat.Depth24PlusStencil8,
            TextureFormat.Depth32FloatStencil8,
            TextureFormat.Stencil8,
        ];

        foreach (TextureFormat format in candidates)
        {
            TextureDesc desc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = format,
                Width = 4,
                Height = 4,
                Depth = 1,
                Usage = TextureUsage.DepthStencil,
                SampleCount = 1,
            };

            if (device.CreateTexture(desc).TryGetValue(out TextureHandle probe))
            {
                device.DestroyTexture(ref probe);
                return format;
            }
        }

        return TextureFormat.Undefined;
    }
}
