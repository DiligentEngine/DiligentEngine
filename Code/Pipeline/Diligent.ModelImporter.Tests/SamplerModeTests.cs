using Diligent.Models;
using Diligent.RHI;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// A model's wrap modes as the renderer's.
[Collection("ModelImporter")]
public sealed class SamplerModeTests
{
    /// The two enumerations list the same three modes in a DIFFERENT order, so this is the case that
    /// fails if the conversion is ever replaced by a cast.
    [Fact]
    public void WrapModesConvertRatherThanCast()
    {
        Assert.Equal(AddressMode.Repeat, ModelSamplerModes.FromWrap(TextureWrap.Repeat));
        Assert.Equal(AddressMode.MirrorRepeat,
            ModelSamplerModes.FromWrap(TextureWrap.MirroredRepeat));
        Assert.Equal(AddressMode.ClampToEdge,
            ModelSamplerModes.FromWrap(TextureWrap.ClampToEdge));
    }

    /// The base colour's sampler is the one a material takes, and a material naming no sampler at
    /// all repeats, which is the format's own default.
    [Fact]
    public void AMaterialTakesItsBaseColourTexturesSampler()
    {
        Models.Model model = new Models.Model();
        TextureSampler sampler = TextureSampler.Create();
        sampler.WrapS = TextureWrap.ClampToEdge;
        sampler.WrapT = TextureWrap.MirroredRepeat;
        int samplerIndex = model.AddSampler(sampler);

        ModelTexture texture = MeshFixture.Gray(128);
        texture.SamplerIndex = samplerIndex;
        int textureIndex = model.AddTexture(texture);

        ModelMaterial material = new ModelMaterial
        {
            BaseColorTextureIndex = textureIndex,
        };
        _ = model.AddMaterial(material);

        ModelSamplerModes.For(model, material, out AddressMode u, out AddressMode v);
        Assert.Equal(AddressMode.ClampToEdge, u);
        Assert.Equal(AddressMode.MirrorRepeat, v);

        ModelMaterial plain = new ModelMaterial();
        _ = model.AddMaterial(plain);
        ModelSamplerModes.For(model, plain, out AddressMode plainU, out AddressMode plainV);
        Assert.Equal(AddressMode.Repeat, plainU);
        Assert.Equal(AddressMode.Repeat, plainV);
    }
}
