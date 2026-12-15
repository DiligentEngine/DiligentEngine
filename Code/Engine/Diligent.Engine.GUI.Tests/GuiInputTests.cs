using Diligent.Core;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.GUI.Tests;

/// The input: where it goes (the root whose GUI is under the pointer, else the screens a game
/// pushed), a press kept by its root, what the action layer hears beside an earlier claim, the keys
/// and Back, and a source bound to another scene. A fitted tier's pointer, the overlay layer modal
/// and a world panel's pointer are with the cases they extend (GuiSubsystemTests,
/// GuiComponentSyncTests).
[Collection("EngineGui")]
public sealed class GuiInputTests
{
    [Fact]
    public void InputGoesToTheRootWhoseGuiIsUnderThePointerAClickLandsAndTheActionLayerHearsWhatTheGuiTook()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        GuiFakeMouse mouse = engine.Devices.FakeMouse;
        Scene level = engine.Scenes.CreateScene("level");
        SceneRoot? hud = engine.Gui.SceneRootFor(level);
        Assert.NotNull(hud);
        hud.ViewportSize = new Float2(800.0f, 600.0f);
        Button button = GuiTestEngine.MakeButton("fire", new Float2(20.0f, 20.0f));
        _ = hud.AddChild(button);
        int clicks = 0;
        _ = button.AddEventListener(EventType.MouseClick, e => clicks++);
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        engine.Frame();

        // Over the button: the scene's root takes the input, and the pointer is the GUI's.
        mouse.X = 50.0f;
        mouse.Y = 30.0f;
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);
        Assert.True(engine.Gui.PointerOverGui);
        Assert.True(engine.PointerClaimed);
        mouse.Down = true;
        engine.Frame();
        mouse.Down = false;
        engine.Frame();
        Assert.Equal(1, clicks);

        // Over empty space: the game's pointer; and the frame's end clears the claim.
        mouse.X = 500.0f;
        engine.Frame();
        Assert.False(engine.Gui.PointerOverGui);
        Assert.False(engine.PointerClaimed);
        mouse.X = 50.0f;
        engine.Frame();
        Assert.True(engine.PointerClaimed);
        engine.Context.EndFrame();
        Assert.False(engine.PointerClaimed);

        // The earlier claim (made first in the lane) stands though the GUI takes nothing.
        engine.Claiming.Claims = true;
        mouse.X = 500.0f;
        engine.Frame();
        Assert.False(engine.Gui.PointerOverGui);
        Assert.True(engine.PointerClaimed);
        engine.Claiming.Claims = false;
        engine.Context.EndFrame();

        // A press stays with the root it began in until it is let go.
        mouse.X = 50.0f;
        mouse.Down = true;
        engine.Frame();
        UIWidget menu = new UIWidget();
        _ = menu.AddChild(GuiTestEngine.MakeButton("menu", new Float2(400.0f, 20.0f)));
        Assert.NotNull(engine.Gui.Screens!.Push(menu));

        // Over the screen's button now, still held.
        mouse.X = 450.0f;
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);
        Assert.True(engine.PointerClaimed, "it began over the GUI");
        mouse.Down = false;
        engine.Frame();
        engine.Frame();
        Assert.Same(engine.Gui.ScreenRoot, engine.Gui.ActiveInputRoot);
        engine.Scenes.DestroyScene(level);

        // Compared, never followed.
        Assert.NotSame(hud, engine.Gui.ActiveInputRoot);
    }

    [Fact]
    public void WithNoGuiUnderThePointerTheKeysGoToTheScreensAGamePushedAndBackPopsOne()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        Assert.NotNull(engine.Gui.Screens!.Push(GuiTestEngine.MakeMenu("play")));
        Assert.NotNull(engine.Gui.Screens.Push(GuiTestEngine.MakeMenu("back")));
        engine.Frame();
        engine.Frame();
        Assert.Equal(2, engine.Gui.Screens.Count);
        engine.Devices.Key(Shell.KeyCode.Escape);
        engine.Frame();
        Assert.Same(engine.Gui.ScreenRoot, engine.Gui.ActiveInputRoot);
        Assert.Equal(1, engine.Gui.Screens.Count);
    }

    /// A back press nothing handles is unhandled; a screen that pops or a binding handles it.
    [Fact]
    public void ABackPressNothingHandlesIsUnhandledAScreenThatPopsOrABindingHandlesIt()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        engine.Frame();
        Assert.False(engine.Gui.BackUnhandled);

        // No screen, no binding: nothing handles it (a phone's platform takes it).
        engine.Devices.Key(Shell.KeyCode.Back);
        engine.Frame();
        Assert.True(engine.Gui.BackUnhandled);
        engine.Frame();
        Assert.True(!engine.Gui.BackUnhandled, "only the frame it was pressed in");

        // A screen over another backs out with it, as with Escape.
        Assert.NotNull(engine.Gui.Screens!.Push(GuiTestEngine.MakeMenu("play")));
        Assert.NotNull(engine.Gui.Screens.Push(GuiTestEngine.MakeMenu("back")));
        engine.Frame();
        engine.Devices.Key(Shell.KeyCode.Back);
        engine.Frame();
        Assert.Equal(1, engine.Gui.Screens.Count);
        Assert.False(engine.Gui.BackUnhandled);
        _ = engine.Gui.Screens.Pop();
        engine.Frame();

        // An action the game binds to it handles it.
        InputMap map = new InputMap();
        ActionSet set = new ActionSet
        {
            Name = "Gameplay",
        };
        InputAction pause = new InputAction
        {
            Name = "Pause",
        };
        Binding back = new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)Shell.KeyCode.Back,
        };
        pause.Bindings.Add(back);
        set.Actions.Add(pause);
        map.Sets.Add(set);
        engine.Input.SetMap(map);
        engine.Devices.Key(Shell.KeyCode.Back);
        engine.Frame();
        Assert.False(engine.Gui.BackUnhandled);
    }

    [Fact]
    public void ASourceBoundToAnotherSceneNeverReachesThisScenesGui()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        GuiFakeMouse mouse = engine.Devices.FakeMouse;
        Scene level = engine.Scenes.CreateScene("level");
        Scene other = engine.Scenes.CreateScene("other");
        SceneRoot? hud = engine.Gui.SceneRootFor(level);
        Assert.NotNull(hud);
        hud.ViewportSize = new Float2(800.0f, 600.0f);
        _ = hud.AddChild(GuiTestEngine.MakeButton("fire", new Float2(20.0f, 20.0f)));
        mouse.X = 50.0f;
        mouse.Y = 30.0f;
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);

        // An editor Game tab on the other scene.
        engine.Input.SetSourceProvider(engine.Devices, other.Key);
        engine.Frame();
        Assert.NotSame(hud, engine.Gui.ActiveInputRoot);
        Assert.False(engine.Gui.PointerOverGui);
        engine.Input.SetSourceProvider(engine.Devices, level.Key);
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);
        engine.Scenes.DestroyScene(other);
        engine.Scenes.DestroyScene(level);
    }
}
