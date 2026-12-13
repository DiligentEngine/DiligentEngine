using Diligent.Engine.Scenes;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Navigation.Tests;

/// The subsystem a run gets with the plugin: it watches every scene for the debug overlay, the
/// ones already live when it joins (the plugin enabled after they were made) included.
public class NavigationSubsystemTests
{
    [Fact]
    public void JoiningARunningHostItWatchesTheScenesAlreadyLiveAndLetsADestroyedOneGo()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        using SceneManager sceneManager = new SceneManager();
        scenes.RegisterManager(sceneManager);
        context.Startup();

        Scene live = sceneManager.CreateScene("live");
        NavigationSubsystem navigation = context.AddSubsystem<NavigationSubsystem>();

        // The scene made before it joined.
        Assert.Equal(1, navigation.WatchedSceneCount);
        Scene later = sceneManager.CreateScene("later");
        Assert.Equal(2, navigation.WatchedSceneCount);

        sceneManager.DestroyScene(live);
        Assert.Equal(1, navigation.WatchedSceneCount);
        sceneManager.DestroyScene(later);
        Assert.Equal(0, navigation.WatchedSceneCount);
        context.RemoveSubsystem<NavigationSubsystem>();
    }
}
