using Diligent.Materials;
using Diligent.Render;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The camera depth prepass holds only what its forward draw will place on exactly the same
/// depth: an opaque material whose shader moves its vertices with a depth program of its own (a
/// surface shader's Vertex()) is drawn without it, as a fading mesh is; masked and blended keep
/// theirs.
public sealed class DepthPrepassCategoryTests
{
    [Fact]
    public void AMaterialWithItsOwnDepthProgramStaysOutOfTheDepthPrepass()
    {
        Material plain = MaterialPresets.CreatePbr("plain");
        Assert.Equal(RenderCategories.Opaque, RenderCategories.CategoryForMaterial(plain));

        Material waves = MaterialPresets.CreatePbr("waves");
        waves.DepthShaderName = "waves.depth";
        Assert.Equal(RenderCategories.Masked, RenderCategories.CategoryForMaterial(waves));

        waves.Pipeline.BlendMode = BlendMode.AlphaBlend;
        Assert.Equal(RenderCategories.Transparent, RenderCategories.CategoryForMaterial(waves));
        Assert.Equal(RenderCategories.Opaque, RenderCategories.CategoryForMaterial(null));
    }
}
