using System;
using Diligent.Imaging;

namespace Diligent.Fonts;

/// Turns an atlas's coverage buffer into an image a renderer can upload.
public static class FontAtlasTexture
{
    /// Expands single channel coverage into RGBA8: white everywhere, with the coverage as alpha.
    ///
    /// White rather than the text colour, because the colour is a per draw thing and the texture
    /// is uploaded once. Tinting at draw time is what lets one atlas serve every colour of text on
    /// screen.
    ///
    /// Null when there is nothing usable to expand, including an atlas whose buffer is SHORTER
    /// than its own dimensions claim, which is a half constructed atlas rather than an empty one.
    public static OwnedImageData? ExpandR8ToRGBA8(IFontAtlas? atlas)
    {
        if (atlas is null)
        {
            return null;
        }

        uint width = atlas.Width;
        uint height = atlas.Height;
        if ((width == 0) || (height == 0))
        {
            return null;
        }

        ReadOnlySpan<byte> coverage = atlas.PixelData;
        int pixelCount = (int)width * (int)height;
        if (coverage.Length < pixelCount)
        {
            return null;
        }

        // Built directly into the buffer the image adopts, rather than into a scratch list that is
        // then copied: an atlas is a megabyte or two and this runs on every load.
        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < pixelCount; i++)
        {
            rgba[(i * 4) + 0] = 255;
            rgba[(i * 4) + 1] = 255;
            rgba[(i * 4) + 2] = 255;
            rgba[(i * 4) + 3] = coverage[i];
        }

        return OwnedImageData.Adopt(width, height, PixelFormat.RGBA8, rgba);
    }
}
