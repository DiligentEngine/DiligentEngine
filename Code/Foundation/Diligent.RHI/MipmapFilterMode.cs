namespace Diligent.RHI;

/// How a sampler filters BETWEEN mip levels. Separate from FilterMode because the two are
/// chosen independently: trilinear is Linear within and Linear between.
public enum MipmapFilterMode : uint
{
    Nearest,
    Linear,
}
