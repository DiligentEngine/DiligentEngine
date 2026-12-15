using Xunit;

namespace Diligent.Scenes.Tests;

/// A scene's key: its own, never another scene's, and none when there is no scene.
public sealed class SceneKeyTests
{
    [Fact]
    public void EachSceneHasAKeyNoOtherSceneHasHad()
    {
        using Scene first = new Scene();
        SceneKey firstKey = first.Key;
        Assert.True(firstKey.IsAssigned);
        Assert.Equal(firstKey, first.Key);

        // A scene made after the first is gone still gets a key of its own, so a key kept past
        // its scene names no scene.
        first.Dispose();
        using Scene second = new Scene();
        Assert.True(second.Key.IsAssigned);
        Assert.NotEqual(firstKey, second.Key);

        Assert.False(SceneKey.None.IsAssigned);
        Assert.Equal(SceneKey.None, default);
    }
}
