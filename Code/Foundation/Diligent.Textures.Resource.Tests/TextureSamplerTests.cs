using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Resource.Tests;

/// The sampler a record asks for. No device needed, which is the point of it having its own place.
public class TextureSamplerTests
{
    /// The mip half of an asset's filter is carried separately, so the texel filters read only
    /// what the name says about texels.
    [Fact]
    public void TheTexelFiltersIgnoreTheMipHalfOfTheName()
    {
        Assert.Equal(FilterMode.Nearest, TextureSamplers.ToFilterMode(TextureFilter.Nearest));
        Assert.Equal(FilterMode.Nearest,
            TextureSamplers.ToFilterMode(TextureFilter.MipmapNearest));
        Assert.Equal(FilterMode.Linear, TextureSamplers.ToFilterMode(TextureFilter.Linear));
        Assert.Equal(FilterMode.Linear, TextureSamplers.ToFilterMode(TextureFilter.MipmapLinear));
    }

    [Fact]
    public void EveryWrapModeMaps()
    {
        Assert.Equal(AddressMode.Repeat, TextureSamplers.ToAddressMode(TextureWrap.Repeat));
        Assert.Equal(AddressMode.ClampToEdge,
            TextureSamplers.ToAddressMode(TextureWrap.ClampToEdge));
        Assert.Equal(AddressMode.ClampToBorder,
            TextureSamplers.ToAddressMode(TextureWrap.ClampToBorder));
        Assert.Equal(AddressMode.MirrorRepeat,
            TextureSamplers.ToAddressMode(TextureWrap.MirroredRepeat));
    }

    [Fact]
    public void TheWrapModesLandOnTheirOwnAxes()
    {
        TextureResource record = new TextureResource
        {
            WrapU = TextureWrap.ClampToEdge,
            WrapV = TextureWrap.MirroredRepeat,
            WrapW = TextureWrap.ClampToBorder,
        };

        SamplerDesc desc = TextureSamplers.Describe(record);
        Assert.Equal(AddressMode.ClampToEdge, desc.AddressU);
        Assert.Equal(AddressMode.MirrorRepeat, desc.AddressV);
        Assert.Equal(AddressMode.ClampToBorder, desc.AddressW);
    }

    /// Trilinear whenever a chain exists. A model import says Linear and means it about texels,
    /// and nearest mip banding on a real chain is never what anybody wanted.
    [Fact]
    public void AChainTurnsOnTrilinearEvenWhenTheAssetOnlySaidLinear()
    {
        TextureResource single = Record(TextureFilter.Linear, TextureFilter.Linear, 1);

        // No chain, nothing to filter between.
        Assert.Equal(MipmapFilterMode.Nearest, TextureSamplers.Describe(single).MipmapFilter);

        TextureResource chained = Record(TextureFilter.Linear, TextureFilter.Linear, 8);
        Assert.Equal(MipmapFilterMode.Linear, TextureSamplers.Describe(chained).MipmapFilter);
    }

    /// And an asset that ASKS for mipmap linear gets it, even with no chain yet: the request is
    /// about intent, and a chain may arrive on the next cook.
    [Fact]
    public void AskingForMipmapLinearIsHonouredWithoutAChain()
    {
        TextureResource record = Record(TextureFilter.MipmapLinear, TextureFilter.Linear, 1);
        Assert.Equal(MipmapFilterMode.Linear, TextureSamplers.Describe(record).MipmapFilter);
    }

    [Fact]
    public void MipmapNearestOnAChainlessTextureStaysNearest()
    {
        TextureResource record = Record(TextureFilter.MipmapNearest, TextureFilter.Linear, 1);
        SamplerDesc desc = TextureSamplers.Describe(record);
        Assert.Equal(MipmapFilterMode.Nearest, desc.MipmapFilter);
        Assert.Equal(FilterMode.Nearest, desc.MinFilter);
    }

    /// One is off, and below one is meaningless, so it clamps rather than disabling filtering
    /// outright.
    [Fact]
    public void AnisotropyClampsAtOne()
    {
        TextureResource none = Record(TextureFilter.Linear, TextureFilter.Linear, 1, 0.0f);
        Assert.Equal(1, TextureSamplers.Describe(none).MaxAnisotropy);

        TextureResource negative = Record(TextureFilter.Linear, TextureFilter.Linear, 1, -4.0f);
        Assert.Equal(1, TextureSamplers.Describe(negative).MaxAnisotropy);

        TextureResource sixteen = Record(TextureFilter.Linear, TextureFilter.Linear, 1, 16.0f);
        Assert.Equal(16, TextureSamplers.Describe(sixteen).MaxAnisotropy);
    }

    private static TextureResource Record(TextureFilter min = TextureFilter.Linear,
        TextureFilter mag = TextureFilter.Linear, uint mipLevels = 1, float anisotropy = 1.0f) =>
        new TextureResource
        {
            MinFilter = min,
            MagFilter = mag,
            MipLevels = mipLevels,
            Anisotropy = anisotropy,
        };
}
