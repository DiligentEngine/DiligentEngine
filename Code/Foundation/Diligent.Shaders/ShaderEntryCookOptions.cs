namespace Diligent.Shaders;

/// What a cook of shaders that name their entry points
/// (ShaderPackCooker.CookEntryShaders) should produce and where from.
public struct ShaderEntryCookOptions
{
    public ShaderEntryCookOptions()
    {
    }

    /// The folder cooked, walked whole (Data/Samples/RHI). The pack names each entry by its
    /// file relative to it.
    public string ShaderDirectory = string.Empty;

    /// SPIR-V and DXIL. WGSL is the engine corpus's alone, and is refused here.
    public CookedShaderFormat[]? Formats = null;
}
