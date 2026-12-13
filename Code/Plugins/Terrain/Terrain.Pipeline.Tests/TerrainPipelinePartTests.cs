using Diligent.Core.Serialization;
using Xunit;

namespace Terrain.Tests;

/// The terrain plugin's Pipeline part: what a tool that loads it can cook, import and create.
///
/// THE PART'S LOAD CASE WAITS FOR `Terrain.Engine`: a Cook host loads a plugin's Engine part as
/// well as its Pipeline one (HostRole.Loads), and the manifest lists an Engine part, so a load
/// of the plugin is refused until that part is in the build. It lands in the Engine part's own
/// suite, as the particles plugin's did.
public class TerrainPipelinePartTests
{
    /// The plugin's authored assets register by name, the terrain, the splatmap and the mask:
    /// one left out reads back as nothing.
    [Fact]
    public void TheAuthoredAssetsAreRegistered()
    {
        SerializableRegistry registry = new SerializableRegistry();
        TerrainPipeline.RegisterAll(registry);
        VegetationPipeline.RegisterAll(registry);
        Assert.True(registry.IsRegistered(TerrainAsset.StableTypeId));
        Assert.True(registry.IsRegistered(SplatmapAsset.StableTypeId));
        Assert.True(registry.IsRegistered(VegetationMaskAsset.StableTypeId));
    }
}
