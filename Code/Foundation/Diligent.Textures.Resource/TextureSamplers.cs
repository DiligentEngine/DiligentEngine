using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// The sampler a cooked record asks for.
///
/// Its own place rather than buried in the factory, because deriving a sampler needs no device and
/// is worth being able to check without one.
public static class TextureSamplers
{
    public static SamplerDesc Describe(TextureResource record)
    {
        System.ArgumentNullException.ThrowIfNull(record);

        SamplerDesc desc = new SamplerDesc
        {
            MinFilter = ToFilterMode(record.MinFilter),
            MagFilter = ToFilterMode(record.MagFilter),

            // Trilinear whenever a chain actually EXISTS. A model import says Linear and means it
            // about the texels, not about the mips, and nearest mip banding on a real chain is
            // never what anybody wanted.
            MipmapFilter =
                ((record.MipLevels > 1) || (record.MinFilter == TextureFilter.MipmapLinear))
                    ? MipmapFilterMode.Linear
                    : MipmapFilterMode.Nearest,

            AddressU = ToAddressMode(record.WrapU),
            AddressV = ToAddressMode(record.WrapV),
            AddressW = ToAddressMode(record.WrapW),

            // One is "off", and below one is meaningless, so it clamps rather than disabling
            // filtering outright.
            MaxAnisotropy = (ushort)((record.Anisotropy < 1.0f) ? 1.0f : record.Anisotropy),
        };

        return desc;
    }

    /// The mip half of the asset's filter is carried by MipmapFilter, so this reads only what it
    /// says about texels.
    public static FilterMode ToFilterMode(TextureFilter filter) =>
        ((filter == TextureFilter.Nearest) || (filter == TextureFilter.MipmapNearest))
            ? FilterMode.Nearest
            : FilterMode.Linear;

    public static AddressMode ToAddressMode(TextureWrap wrap) => wrap switch
    {
        TextureWrap.Repeat => AddressMode.Repeat,
        TextureWrap.ClampToEdge => AddressMode.ClampToEdge,
        TextureWrap.ClampToBorder => AddressMode.ClampToBorder,
        TextureWrap.MirroredRepeat => AddressMode.MirrorRepeat,

        // The Beef's switch was exhaustive over the enum and had no default, so a value outside it
        // could not arise. C# has no such guarantee for an enum, and silently repeating one arm
        // would be the wrong answer rather than no answer.
        _ => AddressMode.Repeat,
    };
}
