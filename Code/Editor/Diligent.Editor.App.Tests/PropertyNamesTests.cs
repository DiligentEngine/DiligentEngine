using Xunit;

namespace Diligent.Editor.App.Tests;

/// A reflected property's name as a row's label.
public class PropertyNamesTests
{
    [Fact]
    public void APropertysNameBecomesARowsLabel()
    {
        Assert.Equal("Casts Shadows", PropertyNames.Prettify("castsShadows"));
        Assert.Equal("Fov Y Radians", PropertyNames.Prettify("fovYRadians"));
        Assert.Equal("Type", PropertyNames.Prettify("type"));
        Assert.Equal("Sky Intensity", PropertyNames.Prettify("skyIntensity"));
        Assert.Equal("IBL", PropertyNames.Prettify("IBL"));
        Assert.Equal("Reflection Probe", PropertyNames.Prettify("ReflectionProbe"));
        Assert.Equal("Light", PropertyNames.ComponentLabel("LightComponent"));
    }
}
