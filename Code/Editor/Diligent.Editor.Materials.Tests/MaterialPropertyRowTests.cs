using Diligent.Materials;
using Xunit;

namespace Diligent.Editor.Materials.Tests;

/// Which row a material property gets is a pure function of its declared type.
public class MaterialPropertyRowTests
{
    [Fact]
    public void OnlyADeclaredColourGetsAColourPicker()
    {
        Assert.Equal(MaterialPropertyRow.Color,
            MaterialPropertyRows.For(MaterialPropertyType.Color));
        Assert.Equal(MaterialPropertyRow.ColorWithIntensity,
            MaterialPropertyRows.For(MaterialPropertyType.ColorHdr));

        // A Float4 that is not declared a colour is four numbers, not a swatch.
        Assert.Equal(MaterialPropertyRow.Numbers4,
            MaterialPropertyRows.For(MaterialPropertyType.Float4));
        Assert.Equal(MaterialPropertyRow.Number,
            MaterialPropertyRows.For(MaterialPropertyType.Float));
        Assert.Equal(MaterialPropertyRow.Texture,
            MaterialPropertyRows.For(MaterialPropertyType.Texture2D));
        Assert.Equal(MaterialPropertyRow.None,
            MaterialPropertyRows.For(MaterialPropertyType.Sampler));
    }

    /// Every value a shader's properties block can declare has a row of its own size: a custom
    /// shader's float2, float3 and int are edited as what they are, not as four floats.
    [Fact]
    public void AShadersFloat2Float3AndIntGetRowsOfTheirOwn()
    {
        Assert.Equal(MaterialPropertyRow.Numbers2,
            MaterialPropertyRows.For(MaterialPropertyType.Float2));
        Assert.Equal(MaterialPropertyRow.Numbers3,
            MaterialPropertyRows.For(MaterialPropertyType.Float3));
        Assert.Equal(MaterialPropertyRow.Integer,
            MaterialPropertyRows.For(MaterialPropertyType.Int));
    }

    [Fact]
    public void TheBuiltinPbrTemplatesColoursLandOnColourRows()
    {
        Material? pbr = MaterialPresets.BuiltinTemplate("forward");
        Assert.NotNull(pbr);
        Assert.True(pbr.FindProperty("BaseColor", out MaterialPropertyDef baseColor));
        Assert.Equal(MaterialPropertyRow.Color, MaterialPropertyRows.For(baseColor.Type));
        Assert.True(pbr.FindProperty("EmissiveColor", out MaterialPropertyDef emissive));
        Assert.Equal(MaterialPropertyRow.ColorWithIntensity,
            MaterialPropertyRows.For(emissive.Type));
    }
}
