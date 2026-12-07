namespace Diligent.Shaders.Resource;

/// One program of a shader: what the shader system registers under one name.
///
/// The Beef held `StringView`s into the ShaderSource it came from, so a program borrowed its
/// source's buffers and could not outlive them. A C# string is immutable and shared by reference,
/// so these ARE the source's strings with nothing copied, and no lifetime to respect.
public sealed class ShaderProgram
{
    /// The shader's name plus the program's suffix ("lava", "lava.depth").
    public string Name = string.Empty;

    public string VertexSource = string.Empty;
    public string FragmentSource = string.Empty;
    public string VertexEntryPoint = string.Empty;
    public string FragmentEntryPoint = string.Empty;
    public ShaderFlags VertexVariantMask = ShaderFlags.None;
    public ShaderFlags FragmentVariantMask = ShaderFlags.None;
}
