namespace Diligent.RHI;

/// What a sampler does with a coordinate outside zero to one.
public enum AddressMode : uint
{
    Repeat,
    MirrorRepeat,
    ClampToEdge,
    /// Reads the sampler's border colour. Not supported everywhere, so a sampler using it
    /// should check the device first.
    ClampToBorder,
}
