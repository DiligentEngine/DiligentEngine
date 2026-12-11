using Xunit;

namespace Diligent.Input.Pipeline.Tests;

/// The authored input map.
public sealed class InputMapAssetTests
{
    /// The editor page never opens on a void: a fresh asset carries one gameplay set with the four
    /// actions nearly every game has, their bindings left for the author.
    ///
    /// What is measured is the CONTENT: neither language needs a registration to walk it.
    [Fact]
    public void AFreshAssetSeedsTheConventionalStarterSet()
    {
        InputMapAsset asset = new InputMapAsset();
        Assert.Empty(asset.Map.Sets);

        asset.SeedDefaultContent();
        Assert.Single(asset.Map.Sets);

        ActionSet gameplay = asset.Map.Sets[0];
        Assert.Equal("Gameplay", gameplay.Name);
        Assert.Equal(4, gameplay.Actions.Count);

        string[] names = ["Move", "Look", "Jump", "Fire"];
        ActionKind[] kinds =
        [
            ActionKind.Axis2D, ActionKind.Axis2D, ActionKind.Button, ActionKind.Button,
        ];
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(names[i], gameplay.Actions[i].Name);
            Assert.Equal(kinds[i], gameplay.Actions[i].Kind);

            // Bindings are the author's to fill in.
            Assert.Empty(gameplay.Actions[i].Bindings);
        }
    }
}
