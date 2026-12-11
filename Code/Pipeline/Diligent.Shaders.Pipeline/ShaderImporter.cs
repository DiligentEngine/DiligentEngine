namespace Diligent.Shaders.Pipeline;

/// Filling a shader asset from a name and its .hlsl path: the authoring call an editor page makes.
/// The entry points keep their defaults (VSMain and PSMain) unless the caller sets them.
public static class ShaderImporter
{
    public static void Import(string name, string file, ShaderAsset outAsset)
    {
        outAsset.Name = name;
        outAsset.FileName.Set(file);
    }
}
