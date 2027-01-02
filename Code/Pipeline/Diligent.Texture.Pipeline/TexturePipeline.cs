namespace Diligent.Texture.Pipeline;

using Diligent.Core.Serialization;

/// Registration for the texture authoring types.
[SerializableRegistry]
public static partial class TexturePipeline
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static TexturePipeline()
    {
        SerializableRenames.Register(
            "Diligent.Textures.Pipeline.TextureAsset",
            "Diligent.Texture.Pipeline.TextureAsset");
        SerializableRenames.Register(
            "Diligent.Textures.Pipeline.RenderTextureAsset",
            "Diligent.Texture.Pipeline.RenderTextureAsset");
    }
}
