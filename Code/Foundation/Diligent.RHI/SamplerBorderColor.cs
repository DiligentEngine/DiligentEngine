namespace Diligent.RHI;

/// The colour ClampToBorder reads. A fixed set rather than a free colour, because that is
/// all the hardware descriptor can encode.
public enum SamplerBorderColor : uint
{
    TransparentBlack,
    OpaqueBlack,
    OpaqueWhite,
}
