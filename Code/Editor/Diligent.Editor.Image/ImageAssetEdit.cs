using Diligent.Imaging;

namespace Diligent.Editor.Image;

/// The image page's headless half: the source format label its facts say.
public static class ImageAssetEdit
{
    public static string PixelFormatLabel(PixelFormat format) => format switch
    {
        PixelFormat.R8 => "R8",
        PixelFormat.RG8 => "RG8",
        PixelFormat.RGB8 => "RGB8",
        PixelFormat.RGBA8 => "RGBA8",
        PixelFormat.RGBA32F => "RGBA32F (HDR)",
        _ => "?",
    };
}
