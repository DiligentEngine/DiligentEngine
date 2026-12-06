namespace Diligent.Shaders;

/// The engine's own shaders (Data/Engine/Shaders) are a file per stage,
/// name.vs.hlsl, name.ps.hlsl or name.cs.hlsl, whose function is main: the corpus's
/// convention, stated once for the provider that serves them and the cook that packs them.
/// A shader of another shape names its entries itself.
public static class ShaderCorpus
{
    public const string EntryPoint = "main";
}
