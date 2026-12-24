using System.Globalization;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Image.IO;
using Diligent.Imaging.Pipeline;

namespace Diligent.Editor.Image;

/// The image page, on the image pages' markup (Data/Editor/ImagePage.xml): the decoded source in
/// the picture, which zooms, pans, shows a channel and reads the pixel under the pointer, beside
/// the asset's fields (its colour space) and what it says of its source (its size, its format),
/// read only. What every asset page does is AssetObjectPage's.
public sealed class ImageEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/ImagePage.xml";

    private readonly ImagePreview? m_preview;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public ImageEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(ImageAsset), MarkupPath)
    {
        if (Content != null)
        {
            m_preview = new ImagePreview(Content);
        }

        LoadPreview();
    }

    // === For tests ===

    public ImagePreview? Preview => m_preview;

    /// Decodes the source file and shows it, with its facts.
    private void LoadPreview()
    {
        ImageAsset? asset = ObjectAs<ImageAsset>();
        if (asset == null)
        {
            return;
        }

        if (asset.FileName.IsEmpty || (Context.Project == null))
        {
            m_preview?.ShowNone("This image names no source file.");
            return;
        }

        string path = Context.Project.SourceFile(asset.FileName.Value);
        Imaging.Image source = new Imaging.Image();
        if (!ImageIO.LoadImage(path, source).IsOk || (source.Width == 0) || (source.Height == 0))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: image source missing or undecodable: {path}");
            m_preview?.ShowNone(string.Create(CultureInfo.InvariantCulture,
                $"{asset.FileName.Value} is missing or did not decode."));
            return;
        }

        SetFact("Dimensions", string.Create(CultureInfo.InvariantCulture,
            $"{source.Width} x {source.Height}"));
        SetFact("Pixel Format", ImageAssetEdit.PixelFormatLabel(source.Format));
        SetFact("Data Size", string.Create(CultureInfo.InvariantCulture,
            $"{source.PixelData.Length / 1024} KiB"));

        // The display is 8-bit: converted through the image library (floats clamp).
        m_preview?.Show(source.ConvertFormat(Imaging.PixelFormat.RGBA8));
    }
}
