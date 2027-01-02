namespace Diligent.Image.Pipeline;

using Diligent.Core.Serialization;

/// Registration for the image authoring types.
[SerializableRegistry]
public static partial class ImagePipeline
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static ImagePipeline()
    {
        SerializableRenames.Register(
            "Diligent.Imaging.Pipeline.ImageAsset",
            "Diligent.Image.Pipeline.ImageAsset");
    }
}
