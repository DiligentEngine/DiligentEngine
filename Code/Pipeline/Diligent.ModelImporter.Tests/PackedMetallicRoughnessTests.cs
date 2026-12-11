using System.Collections.Generic;
using Diligent.Models;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// Baking a format's separate metalness and roughness maps into the one packed map the renderer
/// samples.
[Collection("ModelImporter")]
public sealed class PackedMetallicRoughnessTests
{
    /// The packed convention is green for roughness and blue for metalness. Wiring either source
    /// straight into the packed slot instead would put its value in EVERY channel, so the two
    /// distinct greys here are what tells the two apart.
    [Fact]
    public void TheTwoGreyMapsLandInTheirOwnChannels()
    {
        Models.Model model = new Models.Model();
        int rough = model.AddTexture(MeshFixture.Gray(200));
        int metal = model.AddTexture(MeshFixture.Gray(60));

        List<byte> packed = [];
        PackedMetallicRoughness.Bake(model, rough, metal, packed, out uint width,
            out uint height);
        Assert.Equal(2 * 2 * 4, packed.Count);
        Assert.Equal(2u, width);
        Assert.Equal(2u, height);

        // Red carries nothing.
        Assert.Equal(255, packed[0]);

        // Green is roughness.
        Assert.Equal(200, packed[1]);

        // Blue is metalness.
        Assert.Equal(60, packed[2]);
        Assert.Equal(255, packed[3]);
    }

    /// A MISSING map bakes as identity, so the material's scalar factor still carries the value
    /// rather than being multiplied away by a black channel.
    [Fact]
    public void AMissingMapBakesIdentity()
    {
        Models.Model model = new Models.Model();
        int rough = model.AddTexture(MeshFixture.Gray(200));

        List<byte> packed = [];
        PackedMetallicRoughness.Bake(model, rough, -1, packed, out _, out _);
        Assert.Equal(2 * 2 * 4, packed.Count);
        Assert.Equal(200, packed[1]);
        Assert.Equal(255, packed[2]);
    }

    /// Both sources are DATA maps, so both must be classified linear: decoding one as sRGB would
    /// bend every value it carries.
    [Fact]
    public void BothSourcesClassifyAsData()
    {
        Models.Model model = new Models.Model();
        int rough = model.AddTexture(MeshFixture.Gray(200));
        int metal = model.AddTexture(MeshFixture.Gray(60));

        ModelMaterial material = new ModelMaterial
        {
            SeparateRoughnessTextureIndex = rough,
            SeparateMetalnessTextureIndex = metal,
        };
        _ = model.AddMaterial(material);

        List<bool> linear = [];
        ModelTextureClassify.LinearTextures(model, linear);
        Assert.Equal(2, linear.Count);
        Assert.True(linear[0]);
        Assert.True(linear[1]);
    }

    /// A base colour's alpha uses are each cutoff its materials test at, and whether one blends.
    /// Leaves tested at two cutoffs (the same cutoff twice counts once), a veil blending with the
    /// same texture, glass (transmissive, drawn blended) with another; an opaque material reads no
    /// alpha, and a normal map is no base colour.
    [Fact]
    public void ABaseColoursAlphaUsesAreEachCutoffAndWhetherOneBlends()
    {
        Models.Model model = new Models.Model();
        int leaves = model.AddTexture(MeshFixture.Gray(255));
        int leavesNormal = model.AddTexture(MeshFixture.Gray(255));
        int bark = model.AddTexture(MeshFixture.Gray(255));
        int glassTexture = model.AddTexture(MeshFixture.Gray(255));
        int grass = model.AddTexture(MeshFixture.Gray(255));

        Material(model, AlphaMode.Mask, 0.5f, leaves).NormalTextureIndex = leavesNormal;
        _ = Material(model, AlphaMode.Mask, 0.3f, leaves);
        _ = Material(model, AlphaMode.Mask, 0.5f, leaves);
        _ = Material(model, AlphaMode.Blend, 0.5f, leaves);
        _ = Material(model, AlphaMode.Opaque, 0.5f, bark);
        Material(model, AlphaMode.Opaque, 0.5f, glassTexture).Transmission = 1.0f;
        _ = Material(model, AlphaMode.Mask, 0.45f, grass);

        // Reads no alpha: grass keeps its cutoff's copy.
        _ = Material(model, AlphaMode.Opaque, 0.5f, grass);

        List<TextureAlphaUses> uses = [];
        ModelTextureClassify.ClassifyBaseColorAlpha(model, uses);
        Assert.Equal(5, uses.Count);
        TextureAlphaUses leafUses = uses[leaves];
        Assert.Equal(2, leafUses.Cutoffs.Count);
        Assert.True(leafUses.Cutoffs[0] == ModelTextureClassify.AlphaCutoffStep(0.3f),
            "ascending, once each");
        Assert.Equal(ModelTextureClassify.AlphaCutoffStep(0.5f), leafUses.Cutoffs[1]);
        Assert.True(leafUses.Blended);
        Assert.True(leafUses.OwnCutoff == 0,
            "the veil blends with it: its own asset stays plain");
        Assert.Empty(uses[leavesNormal].Cutoffs);
        Assert.Empty(uses[bark].Cutoffs);
        Assert.False(uses[bark].Blended);
        Assert.True(uses[glassTexture].Blended);
        Assert.True(uses[grass].OwnCutoff == ModelTextureClassify.AlphaCutoffStep(0.45f),
            "its own asset keeps the cutoff");
        Assert.NotEqual(
            ModelTextureClassify.AlphaCopySuffix(ModelTextureClassify.AlphaCutoffStep(0.5f)),
            ModelTextureClassify.AlphaCopySuffix(ModelTextureClassify.AlphaCutoffStep(0.3f)));
    }

    private static ModelMaterial Material(Models.Model model, AlphaMode mode, float cutoff,
        int baseColour)
    {
        ModelMaterial material = new ModelMaterial
        {
            AlphaMode = mode,
            AlphaCutoff = cutoff,
            BaseColorTextureIndex = baseColour,
        };
        _ = model.AddMaterial(material);
        return material;
    }
}
