using Diligent.Core.Serialization;
using Xunit;

namespace Navigation.Tests;

/// The navigation plugin's Pipeline part: what a tool that loads it can cook and create.
///
/// THE PART'S LOAD CASE WAITS FOR `Navigation.Engine` and `Navigation.Editor`: a Cook host loads
/// a plugin's Engine part as well as its Pipeline one, and the package manifest lists three
/// parts, so a load of the plugin is refused until they are in the build. It lands in the Engine
/// part's own suite when they do, as the terrain and particles plugins' did.
public class NavigationPipelinePartTests
{
    /// The zone asset registers by name: left out, it reads back as nothing.
    [Fact]
    public void TheZoneAssetIsRegistered()
    {
        SerializableRegistry registry = new SerializableRegistry();
        NavigationPipeline.RegisterAll(registry);
        Assert.True(registry.IsRegistered(NavigationZoneAsset.StableTypeId));
        Assert.Equal(1, registry.Count);
    }
}
