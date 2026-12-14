using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Shell.Tests;

/// GuiInputBridge: synthetic platform InputEvents translated into EventDispatcher injections
/// (hover, click, key, text, pad, touch, drops), the enums mapped, a ContentFit applied; and
/// ShellClipboard over a shell's clipboard.
///
/// ALL THIRTY CASES OF THE BEEF SUITE, and one more: the five run lengths the Beef asserted at
/// COMPILE time, with Compiler.Assert inside the key mapper, which C# cannot do. They are checked
/// here with the rest of the mapping, as the Core suites' layout facts are.
public class BridgeTests
{
    [Fact]
    public void MouseMoveDrivesHover()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(10.0f, 10.0f), new Float2(50.0f, 50.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        int enter = 0;
        _ = child.AddEventListener(EventType.MouseEnter, e => enter++);

        // A bare panel leaves the pointer to the game.
        Assert.False(bridge.Dispatch(BridgeFixtures.MouseMove(20.0f, 20.0f)));
        Assert.Same(child, root.EventDispatcher.OverNode);
        Assert.Equal(1, enter);
    }

    [Fact]
    public void LeftPressAndReleaseBecomeAClickButtonMappingIsExplicit()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        // A click focuses what takes focus.
        child.TabFocusable = true;
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        int clicks = 0;
        MouseButton downButton = MouseButton.Left;
        _ = child.AddEventListener(EventType.MouseClick, e => clicks++);
        _ = child.AddEventListener(
            EventType.MouseDown, e => downButton = ((MouseEvent)e).Button);

        // Only the left button activates (right and middle deliver Down and Up for context menus
        // but never click).
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 20.0f, 20.0f,
            Diligent.Shell.MouseButton.Left));
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonUp, 20.0f, 20.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.Equal(1, clicks);
        Assert.Same(child, root.EventDispatcher.FocusNode);

        // The shell's Middle (index 1) maps to the GUI's Middle (index 2), explicitly, not by
        // value.
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 20.0f, 20.0f,
            Diligent.Shell.MouseButton.Middle));
        Assert.Equal(MouseButton.Middle, downButton);
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonUp, 20.0f, 20.0f,
            Diligent.Shell.MouseButton.Middle));

        // Still one: the middle press did not add a click.
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void KeyAndTextRouteToTheFocusNodeWithMappedModifiers()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        root.EventDispatcher.FocusNode = child;

        uint seenMods = 0;
        string seenText = string.Empty;
        _ = child.AddEventListener(EventType.KeyDown, e => seenMods = ((KeyEvent)e).Modifiers);
        _ = child.AddEventListener(
            EventType.TextInput, e => seenText = ((TextInputEvent)e).Text);

        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.A,
            Diligent.Shell.KeyModifiers.LeftCtrl));
        _ = bridge.Dispatch(BridgeFixtures.TextEvent("hi"));
        Assert.True((seenMods & Events.KeyModCtrl) != 0);
        Assert.Equal("hi", seenText);
    }

    [Fact]
    public void NavigationKeysMapPlatformKeyCodeToTheGUIKeyCode()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        root.EventDispatcher.FocusNode = child;

        uint seenKey = 0xFFFFFFFF;
        _ = child.AddEventListener(EventType.KeyDown, e => seenKey = ((KeyEvent)e).KeyCode);

        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.Backspace));
        Assert.Equal((uint)KeyCode.Backspace, seenKey);
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.Left));
        Assert.Equal((uint)KeyCode.Left, seenKey);
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.Home));
        Assert.Equal((uint)KeyCode.Home, seenKey);

        // The editing shortcut letters map through so Ctrl with A, C, V or X reaches widgets.
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.A));
        Assert.Equal((uint)KeyCode.A, seenKey);
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.V));
        Assert.Equal((uint)KeyCode.V, seenKey);

        // Every letter, digit and F1 to F12 maps through, for bindings (ctrl-s, f5); what a key
        // types still arrives as text, not from its code.
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.B));
        Assert.Equal((uint)KeyCode.B, seenKey);
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.Num7));
        Assert.Equal((uint)KeyCode.Num7, seenKey);
        _ = bridge.Dispatch(BridgeFixtures.Key(
            Diligent.Shell.InputEventKind.KeyDown, Diligent.Shell.KeyCode.F5));
        Assert.Equal((uint)KeyCode.F5, seenKey);

        // The rest of the keyboard too: punctuation, the keypad apart from the digits, F13 to
        // F24, the lock keys and the modifier keys themselves.
        Diligent.Shell.KeyCode[] fromKeys =
        [
            Diligent.Shell.KeyCode.F13, Diligent.Shell.KeyCode.F24,
            Diligent.Shell.KeyCode.Minus, Diligent.Shell.KeyCode.Slash,
            Diligent.Shell.KeyCode.Grave, Diligent.Shell.KeyCode.Keypad5,
            Diligent.Shell.KeyCode.KeypadEnter, Diligent.Shell.KeyCode.KeypadDecimal,
            Diligent.Shell.KeyCode.CapsLock, Diligent.Shell.KeyCode.Pause,
            Diligent.Shell.KeyCode.Menu, Diligent.Shell.KeyCode.LeftShift,
            Diligent.Shell.KeyCode.Back, Diligent.Shell.KeyCode.RightGui,
        ];

        // Back: a phone's back button.
        KeyCode[] toKeys =
        [
            KeyCode.F13, KeyCode.F24, KeyCode.Minus, KeyCode.Slash, KeyCode.Grave,
            KeyCode.Keypad5, KeyCode.KeypadEnter, KeyCode.KeypadDecimal, KeyCode.CapsLock,
            KeyCode.Pause, KeyCode.Menu, KeyCode.LeftShift, KeyCode.Back, KeyCode.RightSuper,
        ];

        for (int i = 0; i < fromKeys.Length; i++)
        {
            _ = bridge.Dispatch(BridgeFixtures.Key(
                Diligent.Shell.InputEventKind.KeyDown, fromKeys[i]));
            Assert.Equal((uint)toKeys[i], seenKey);
        }
    }

    [Fact]
    public void TextInputTargetFollowsFocusOfAnEditableWidget()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        TextField field = new TextField
        {
            // Covers (0,0) to (100,24).
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(field);

        Diligent.Shell.Null.NullWindow window =
            new Diligent.Shell.Null.NullWindow(1, new Diligent.Shell.WindowSettings());
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        bridge.SetTextInputTarget(window);

        Assert.False(window.IsTextInputActive);

        // Click the field, which focuses it, and the bridge enables the window's text input.
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 10.0f, 10.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.Same(field, root.EventDispatcher.FocusNode);
        Assert.True(window.IsTextInputActive);

        // Click off the field (onto the non editable root): focus leaves, text input disabled.
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 150.0f, 150.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.NotSame(field, root.EventDispatcher.FocusNode);
        Assert.False(window.IsTextInputActive);
    }

    [Fact]
    public void APasswordFieldStartsSecretTextInputAndAMoveToAPlainFieldSwitchesItBack()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        TextField password = new TextField
        {
            IsPassword = true,

            // Covers (0,0) to (100,24).
            Size = new Float2(100.0f, 24.0f),
        };

        TextField field = new TextField
        {
            Position = new Float2(0.0f, 50.0f),
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(password);
        root.AddChild(field);

        Diligent.Shell.Null.NullWindow window =
            new Diligent.Shell.Null.NullWindow(1, new Diligent.Shell.WindowSettings());
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        bridge.SetTextInputTarget(window);

        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 10.0f, 10.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.True(window.IsTextInputActive);

        // The IME keeps out.
        Assert.Equal(Diligent.Shell.TextInputKind.Secret, window.ActiveTextInputKind);
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 10.0f, 60.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.Same(field, root.EventDispatcher.FocusNode);
        Assert.True(window.IsTextInputActive);
        Assert.Equal(Diligent.Shell.TextInputKind.Text, window.ActiveTextInputKind);
    }

    [Fact]
    public void ContentFitMapsWindowPositionIntoContentSpace()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(10.0f, 10.0f), new Float2(50.0f, 50.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        ContentFit fit = new ContentFit
        {
            Region = new Rectangle(0.0f, 0.0f, 400.0f, 400.0f),
            ContentSize = new Float2(200.0f, 200.0f),
            Mode = FitMode.Stretch,
        };

        bridge.SetContentFit(fit);

        // Window (40,40) becomes content (20,20), which is inside the child.
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(40.0f, 40.0f));
        Assert.Same(child, root.EventDispatcher.OverNode);
        Assert.True(BridgeFixtures.Near(root.EventDispatcher.MousePosition.X, 20.0f));
    }

    [Fact]
    public void UnroutableEventsReturnFalse()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        // No window size: a finger is not placed.
        Diligent.Shell.InputEvent touch = new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.TouchDown,
        };

        Assert.False(bridge.Dispatch(touch));

        // A gamepad button the GUI does not take.
        Diligent.Shell.InputEvent paddle = new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.GamepadButtonDown,
            PadButton = Diligent.Shell.GamepadButton.LeftPaddle1,
        };

        Assert.False(bridge.Dispatch(paddle));
    }

    [Fact]
    public void ShellClipboardAdaptsTheShellClipboardToTheGUIsIClipboardAndRoundTripsText()
    {
        // In memory clipboard backing.
        Diligent.Shell.Null.NullShell shell = new Diligent.Shell.Null.NullShell();
        ShellClipboard clipboard = new ShellClipboard(shell);

        Assert.False(clipboard.HasText);
        clipboard.SetText("copied");
        Assert.True(clipboard.HasText);
        StringBuilder text = new StringBuilder();
        clipboard.GetText(text);
        Assert.Equal("copied", text.ToString());

        // Reached the shell.
        Assert.Equal("copied", shell.GetClipboardText());

        // A null shell degrades safely (no throw, empty text).
        ShellClipboard none = new ShellClipboard(null);
        Assert.False(none.HasText);
        StringBuilder nothing = new StringBuilder();
        none.GetText(nothing);
        Assert.Equal(0, nothing.Length);
        none.SetText("ignored");
    }

    [Fact]
    public void PumpFromSurfaceCarriesAClicksModifiers()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        uint seenMods = 0;
        _ = child.AddEventListener(EventType.MouseDown, e => seenMods = ((MouseEvent)e).Modifiers);

        MockInputManager manager = new MockInputManager();
        // Held as the button went down.
        manager.MouseMock.Mods = Diligent.Shell.KeyModifiers.LeftShift;
        manager.MouseMock.Window = 1;
        manager.MouseMock.At = new Float2(10.0f, 10.0f);
        manager.MouseMock.LeftPressed = true;

        Diligent.Shell.InputSurface surface = new Diligent.Shell.InputSurface(manager, 1,
            new ContentFit(new Rectangle(0.0f, 0.0f, 200.0f, 200.0f), new Float2(200.0f, 200.0f),
                FitMode.Stretch));

        // Gate the surface active (hovered and focused) with the content cursor over the child.
        surface.ApplyGate(
            true, true, false, new Float2(10.0f, 10.0f), new Float2(0.0f, 0.0f));

        bridge.PumpFromSurface(surface);

        // Shift reached the widget with the click.
        Assert.True((seenMods & Events.KeyModShift) != 0);
    }

    [Fact]
    public void TheDPadAndTheLeftStickMoveFocusAButtonRunsItsBinding()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Button top = new Button
        {
            Size = new Float2(60.0f, 20.0f),
        };

        Button bottom = new Button
        {
            Position = new Float2(0.0f, 50.0f),
            Size = new Float2(60.0f, 20.0f),
        };

        root.AddChild(top);
        root.AddChild(bottom);
        EventDispatcher d = root.EventDispatcher;
        GuiInputBridge bridge = new GuiInputBridge(d);
        d.FocusNode = top;

        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonDown,
            Diligent.Shell.GamepadButton.DPadDown)));
        Assert.Same(bottom, d.FocusNode);
        Assert.True(d.IsHoldingDirection);
        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonUp,
            Diligent.Shell.GamepadButton.DPadDown)));
        Assert.False(d.IsHoldingDirection);

        // The stick: past half way holds Up, a resting wobble near the threshold does not chatter.
        Assert.True(bridge.Dispatch(
            BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftY, -0.8f)));
        Assert.Same(top, d.FocusNode);

        // Still held (above release).
        _ = bridge.Dispatch(BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftY, -0.45f));
        Assert.True(d.IsHoldingDirection);
        _ = bridge.Dispatch(BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftY, -0.1f));
        Assert.False(d.IsHoldingDirection);

        // East through a binding.
        bool back = false;
        _ = root.OnCommand("back", (ref CommandEvent command) => back = true);
        Assert.True(root.Context.Keymap.Bind("pad-east", "back"));
        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonDown,
            Diligent.Shell.GamepadButton.East)));

        // On its release.
        Assert.False(back);
        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonUp,
            Diligent.Shell.GamepadButton.East)));
        Assert.True(back);
    }

    /// A game under the GUI reads the press: a Resume taken on it would hand the game that press.
    [Fact]
    public void APadButtonActsOnItsReleaseAndOnlyWhereTheFocusWasWhenItWentDown()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Button top = new Button
        {
            Size = new Float2(60.0f, 20.0f),
        };

        Button bottom = new Button
        {
            Position = new Float2(0.0f, 50.0f),
            Size = new Float2(60.0f, 20.0f),
        };

        root.AddChild(top);
        root.AddChild(bottom);
        int clicks = 0;
        _ = top.AddEventListener(EventType.MouseClick, e => clicks++);
        _ = bottom.AddEventListener(EventType.MouseClick, e => clicks++);
        EventDispatcher d = root.EventDispatcher;
        GuiInputBridge bridge = new GuiInputBridge(d);
        d.FocusNode = top;

        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonDown,
            Diligent.Shell.GamepadButton.South)));
        Assert.Equal(0, clicks);
        Assert.True(bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonUp,
            Diligent.Shell.GamepadButton.South)));
        Assert.Equal(1, clicks);

        // Pressed on one button and released after the focus moved: neither acts.
        _ = bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonDown,
            Diligent.Shell.GamepadButton.South));
        d.FocusNode = bottom;
        _ = bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonUp,
            Diligent.Shell.GamepadButton.South));
        Assert.Equal(1, clicks);

        // A release with no press before it (held as the GUI came up) does nothing.
        _ = bridge.Dispatch(BridgeFixtures.Pad(
            Diligent.Shell.InputEventKind.GamepadButtonUp,
            Diligent.Shell.GamepadButton.South));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void TheRightStickIsTheDispatchersScrollStickEachAxisAsItMoves()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        EventDispatcher d = root.EventDispatcher;
        GuiInputBridge bridge = new GuiInputBridge(d);
        Assert.True(bridge.Dispatch(
            BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.RightY, 0.7f)));
        Assert.True(BridgeFixtures.Near(d.ScrollStick.Y, 0.7f));
        Assert.True(bridge.Dispatch(
            BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.RightX, -0.3f)));
        Assert.True(BridgeFixtures.Near(d.ScrollStick.X, -0.3f));

        // The other axis kept.
        Assert.True(BridgeFixtures.Near(d.ScrollStick.Y, 0.7f));

        // It moves no focus.
        Assert.False(d.IsHoldingDirection);
    }

    [Fact]
    public void AKeymapFilledFromTheGamesInputMapFollowsItsBindings()
    {
        Diligent.Input.InputMap map = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet menu = new Diligent.Input.ActionSet
        {
            Name = "Menu",
        };

        Diligent.Input.InputAction backAction = new Diligent.Input.InputAction
        {
            Name = "Back",
        };

        Diligent.Input.Binding escape = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.Key,
            Code = (uint)Diligent.Shell.KeyCode.Escape,
        };

        Diligent.Input.Binding east = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.GamepadButton,
            Code = (uint)Diligent.Shell.GamepadButton.East,
        };

        // An axis: not a keystroke, skipped.
        Diligent.Input.Binding stick = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.GamepadAxis,
        };

        backAction.Bindings.Add(escape);
        backAction.Bindings.Add(east);
        backAction.Bindings.Add(stick);
        menu.Actions.Add(backAction);
        map.Sets.Add(menu);

        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Assert.Equal(
            2u,
            Keymaps.BindFromInputMap(
                root.Context.Keymap, map, [new InputMapCommand("Back", "back")]));

        int backs = 0;
        _ = root.OnCommand("back", (ref CommandEvent command) => backs++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        d.InjectPadButton(PadButton.East);
        Assert.Equal(2, backs);
    }

    [Fact]
    public void TheCursorFollowsTheNodeUnderThePointerDispatchSaysWhetherTheGUIUsedIt()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        TextField field = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(field);
        field.Cursor = Cursor.Text;
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        MockMouse mouse = new MockMouse();
        bridge.SetCursorTarget(mouse);

        // Over the field: the GUI's.
        Assert.True(bridge.Dispatch(BridgeFixtures.MouseMove(10.0f, 10.0f)));
        Assert.Equal(Diligent.Shell.CursorType.Text, mouse.Cursor);

        // Over nothing that takes it.
        Assert.False(bridge.Dispatch(BridgeFixtures.MouseMove(150.0f, 150.0f)));
        Assert.Equal(Diligent.Shell.CursorType.Default, mouse.Cursor);
        int sets = mouse.CursorSets;
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(160.0f, 150.0f));

        // Unchanged: not set again.
        Assert.Equal(sets, mouse.CursorSets);
        Assert.False(bridge.IsPointerOverGui);
    }

    [Fact]
    public void TheHostsInputKindTrackerPassesEachChangeOnAndAPadHidesTheCursorItShowsAgain()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        EventDispatcher d = root.EventDispatcher;
        GuiInputBridge bridge = new GuiInputBridge(d);
        MockMouse mouse = new MockMouse();
        bridge.SetCursorTarget(mouse);

        // The host's, which it updates from its devices.
        Diligent.Input.InputKindTracker tracker = new Diligent.Input.InputKindTracker();
        bridge.SetInputKindTracker(tracker);
        bridge.SyncCursor();

        // Its kind when attached is not passed.
        Assert.Equal(InputKind.Keyboard, d.InputKind);

        // A stick pushed.
        tracker.SetKind(Diligent.Input.InputKind.Pad);
        bridge.SyncCursor();
        Assert.Equal(InputKind.Pad, d.InputKind);
        Assert.False(mouse.Visible);

        // A press the GUI is given says its own.
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(InputKind.Pointer, d.InputKind);

        // The tracker has not changed: nothing passed over it.
        bridge.SyncCursor();
        Assert.Equal(InputKind.Pointer, d.InputKind);
        Assert.True(mouse.Visible);

        tracker.SetKind(Diligent.Input.InputKind.Keyboard);
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(20.0f, 20.0f));
        Assert.Equal(InputKind.Keyboard, d.InputKind);

        // Hidden once, shown once.
        Assert.Equal(2, mouse.VisibilitySets);
    }

    [Fact]
    public void TouchEventsTapAButtonPlacedWithTheWindowsSizeTheMouseCopiesAreDropped()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Button button = new Button
        {
            Position = new Float2(20.0f, 20.0f),
            Size = new Float2(80.0f, 40.0f),
        };

        root.AddChild(button);
        int clicks = 0;
        button.SetOnClick(() => clicks++);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        // No window size yet.
        Assert.False(bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchDown, 3, 0.2f, 0.2f)));
        bridge.SetWindowSize(new Float2(200.0f, 200.0f));

        // (40, 40).
        Assert.True(bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchDown, 3, 0.2f, 0.2f)));

        // The platform's copy of the finger as the mouse: ignored while it is down...
        Assert.False(bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 40.0f, 40.0f,
            Diligent.Shell.MouseButton.Left)));
        Assert.True(bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchUp, 3, 0.2f, 0.2f)));
        Assert.Equal(1, clicks);

        // ...and after it, at the finger's last place.
        Assert.False(bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonUp, 40.0f, 40.0f,
            Diligent.Shell.MouseButton.Left)));
        Assert.False(bridge.Dispatch(BridgeFixtures.MouseMove(40.0f, 40.0f)));

        // No hover left behind by the copy.
        Assert.False(button.Hovered);
        Assert.Equal(1, clicks);

        // The real mouse, elsewhere.
        Assert.True(bridge.Dispatch(BridgeFixtures.MouseMove(60.0f, 50.0f)));
        Assert.True(button.Hovered);
    }

    [Fact]
    public void PumpFromSurfaceForwardsThePolledFingerDownWhenItAppearsUpWhenItIsGone()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Button button = new Button
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(button);
        int clicks = 0;
        button.SetOnClick(() => clicks++);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        MockInputManager manager = new MockInputManager(true);
        Diligent.Shell.InputSurface surface = new Diligent.Shell.InputSurface(
            manager,
            1,
            new ContentFit(
                new Rectangle(0.0f, 0.0f, 200.0f, 200.0f),
                new Float2(200.0f, 200.0f),
                FitMode.Stretch));

        surface.SetWindowSize(new Float2(200.0f, 200.0f));
        manager.TouchMock.Points.Add(
            new Diligent.Shell.TouchPoint(9, 0.25f, 0.25f, 1.0f, 50.0f, 50.0f));
        bridge.PumpFromSurface(surface);
        Assert.True(root.EventDispatcher.IsTouchActive);
        Assert.True(button.Pressed);
        manager.TouchMock.Points.Clear();
        bridge.PumpFromSurface(surface);
        Assert.False(root.EventDispatcher.IsTouchActive);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AFingerCancelledEndsItsGestureTwoPolledFingersMakeOneATrackpadsPinchIsTheMouses()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Panel pad = new Panel
        {
            Size = new Float2(200.0f, 200.0f),

            // Its fingers its own.
            TouchActions = 0,
        };

        root.AddChild(pad);
        List<string> seen = [];
        PointerType pointer = PointerType.Touch;
        float scale = 0.0f;
        EventType[] types =
        [
            EventType.GestureStart, EventType.GestureChange, EventType.GestureEnd,
            EventType.GestureCancel,
        ];

        foreach (EventType type in types)
        {
            _ = pad.AddEventListener(type, e =>
            {
                seen.Add(Events.EventTypeName(e.Type));
                pointer = ((GestureEvent)e).Pointer;
                scale = ((GestureEvent)e).Scale;
            });
        }

        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        bridge.SetWindowSize(new Float2(200.0f, 200.0f));

        // Two fingers, then one taken back by the platform.
        _ = bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchDown, 1, 0.3f, 0.5f));
        Assert.True(bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchDown, 2, 0.7f, 0.5f)));
        Assert.Single(seen);
        Assert.Equal("gesturestart", seen[^1]);
        Assert.True(bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchCancel, 2, 0.7f, 0.5f)));
        Assert.Equal("gesturecancel", seen[^1]);
        _ = bridge.Dispatch(BridgeFixtures.Finger(
            Diligent.Shell.InputEventKind.TouchUp, 1, 0.3f, 0.5f));

        // Two fingers polled from a surface, spreading.
        MockInputManager manager = new MockInputManager(true);
        Diligent.Shell.InputSurface surface = new Diligent.Shell.InputSurface(
            manager,
            1,
            new ContentFit(
                new Rectangle(0.0f, 0.0f, 200.0f, 200.0f),
                new Float2(200.0f, 200.0f),
                FitMode.Stretch));

        surface.SetWindowSize(new Float2(200.0f, 200.0f));
        manager.TouchMock.Points.Add(
            new Diligent.Shell.TouchPoint(5, 0.4f, 0.5f, 1.0f, 80.0f, 100.0f));
        manager.TouchMock.Points.Add(
            new Diligent.Shell.TouchPoint(6, 0.6f, 0.5f, 1.0f, 120.0f, 100.0f));
        bridge.PumpFromSurface(surface);
        Assert.Equal("gesturestart", seen[^1]);
        manager.TouchMock.Points[0] =
            new Diligent.Shell.TouchPoint(5, 0.3f, 0.5f, 1.0f, 60.0f, 100.0f);
        manager.TouchMock.Points[1] =
            new Diligent.Shell.TouchPoint(6, 0.7f, 0.5f, 1.0f, 140.0f, 100.0f);
        bridge.PumpFromSurface(surface);
        Assert.True(BridgeFixtures.Near(scale, 2.0f));
        manager.TouchMock.Points.Clear();
        bridge.PumpFromSurface(surface);
        Assert.Equal("gestureend", seen[^1]);

        // A trackpad's pinch, at the mouse: the same events, the mouse's.
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(100.0f, 100.0f));
        Diligent.Shell.InputEvent pinch = new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.PinchBegin,
        };

        Assert.True(bridge.Dispatch(pinch));
        pinch.Kind = Diligent.Shell.InputEventKind.PinchUpdate;
        pinch.Value = 1.5f;
        Assert.True(bridge.Dispatch(pinch));
        Assert.True(BridgeFixtures.Near(scale, 1.5f));
        Assert.Equal(PointerType.Mouse, pointer);
        pinch.Kind = Diligent.Shell.InputEventKind.PinchEnd;
        Assert.True(bridge.Dispatch(pinch));
        Assert.Equal("gestureend", seen[^1]);
    }

    [Fact]
    public void AnIMEsCompositionReachesTheFocusedFieldAndTheWindowLearnsWhereItTypes()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        TextField field = new TextField
        {
            Position = new Float2(20.0f, 40.0f),
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(field);
        Diligent.Shell.Null.NullWindow window =
            new Diligent.Shell.Null.NullWindow(1, new Diligent.Shell.WindowSettings());
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        bridge.SetTextInputTarget(window);
        _ = bridge.Dispatch(BridgeFixtures.ButtonEvent(
            Diligent.Shell.InputEventKind.MouseButtonDown, 30.0f, 50.0f,
            Diligent.Shell.MouseButton.Left));
        Assert.True(field.IsFocused);

        // Where the field types: its line, in window coordinates.
        Assert.Equal(20, window.LastTextInputArea.X);
        Assert.True(window.LastTextInputArea.Y >= 40);
        Assert.True(window.LastTextInputArea.Y < 64);

        Diligent.Shell.InputEvent editing = BridgeFixtures.TextEvent(
            "nihon", Diligent.Shell.InputEventKind.TextEditing);
        editing.EditCursor = 5;
        Assert.True(bridge.Dispatch(editing));

        // Shown, not yet the value.
        Assert.Equal(0, field.Text.Length);

        // The committed text.
        _ = bridge.Dispatch(BridgeFixtures.TextEvent("日本"));
        Assert.Equal("日本", field.Text);
    }

    [Fact]
    public void OSFileDropsForItsWindowGroupedByWhereTheyLandedGoToTheDispatcherAsDrops()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node target = BridgeFixtures.NewPanel(
            new Float2(0.0f, 0.0f), new Float2(200.0f, 200.0f));
        target.DropTypes = "files";
        root.AddChild(target);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        List<int> sizes = [];
        _ = target.AddEventListener(EventType.Drop, e =>
        {
            List<string> paths = [];
            Events.DroppedPaths(((DragEvent)e).Payload, paths);
            sizes.Add(paths.Count);
        });

        List<Diligent.Shell.DroppedFile> drops =
        [
            BridgeFixtures.Drop(7, 20.0f, 20.0f, "/a"),

            // The same drop.
            BridgeFixtures.Drop(7, 20.0f, 20.0f, "/b"),
            BridgeFixtures.Drop(9, 20.0f, 20.0f, "/other window"),

            // Another drop.
            BridgeFixtures.Drop(7, 60.0f, 60.0f, "/c"),
        ];

        Assert.True(bridge.DispatchFileDrops(drops, 7));
        Assert.Equal(2, sizes.Count);
        Assert.Equal(2, sizes[0]);
        Assert.Equal(1, sizes[1]);

        // A drop the OS names no window for is this window's.
        List<Diligent.Shell.DroppedFile> unnamed = [BridgeFixtures.Drop(0, 30.0f, 30.0f, "/d")];
        Assert.True(bridge.DispatchFileDrops(unnamed, 7));
        Assert.Equal(3, sizes.Count);
    }

    [Fact]
    public void EitherSideOfAModifierPairMapsToItsModifier()
    {
        Assert.Equal(
            Events.KeyModShift,
            GuiInputBridge.MapModifiers(Diligent.Shell.KeyModifiers.RightShift));
        Assert.Equal(
            Events.KeyModCtrl,
            GuiInputBridge.MapModifiers(Diligent.Shell.KeyModifiers.RightCtrl));
        Assert.Equal(
            Events.KeyModAlt,
            GuiInputBridge.MapModifiers(Diligent.Shell.KeyModifiers.LeftAlt));
        Assert.Equal(
            Events.KeyModSuper,
            GuiInputBridge.MapModifiers(Diligent.Shell.KeyModifiers.RightGui));
        Assert.Equal(
            Events.KeyModShift | Events.KeyModCtrl,
            GuiInputBridge.MapModifiers(
                Diligent.Shell.KeyModifiers.LeftShift | Diligent.Shell.KeyModifiers.RightCtrl));

        // Locks are not modifiers.
        Assert.Equal(
            0u,
            GuiInputBridge.MapModifiers(
                Diligent.Shell.KeyModifiers.CapsLock | Diligent.Shell.KeyModifiers.NumLock));
    }

    [Fact]
    public void KeysInsideARunMapByOffsetAndAKeyNoListNamesIsUnknown()
    {
        Assert.Equal(
            (uint)KeyCode.KeypadDivide,
            GuiInputBridge.MapKey(Diligent.Shell.KeyCode.KeypadDivide));
        Assert.Equal(
            (uint)KeyCode.PrintScreen,
            GuiInputBridge.MapKey(Diligent.Shell.KeyCode.PrintScreen));
        Assert.Equal(
            (uint)KeyCode.RightAlt, GuiInputBridge.MapKey(Diligent.Shell.KeyCode.RightAlt));
        Assert.Equal((uint)KeyCode.Z, GuiInputBridge.MapKey(Diligent.Shell.KeyCode.Z));
        Assert.Equal((uint)KeyCode.Num0, GuiInputBridge.MapKey(Diligent.Shell.KeyCode.Num0));
        Assert.Equal((uint)KeyCode.F12, GuiInputBridge.MapKey(Diligent.Shell.KeyCode.F12));
        Assert.Equal(
            (uint)KeyCode.Unknown, GuiInputBridge.MapKey(Diligent.Shell.KeyCode.Unknown));
    }

    /// WHAT THE BEEF ASSERTED AT COMPILE TIME, with five Compiler.Assert statements inside the key
    /// mapper: each run of keys is as long on both sides, so a key added to one list breaks the
    /// map at the build rather than in a game's hands. C# has no comptime assert, so the five
    /// facts are checked here, as Core's layout facts are.
    [Fact]
    public void EachRunOfKeysIsAsLongOnBothSidesOfTheMap()
    {
        Assert.Equal(
            (uint)Diligent.Shell.KeyCode.F24 - (uint)Diligent.Shell.KeyCode.F13,
            (uint)KeyCode.F24 - (uint)KeyCode.F13);
        Assert.Equal(
            (uint)Diligent.Shell.KeyCode.Slash - (uint)Diligent.Shell.KeyCode.Minus,
            (uint)KeyCode.Slash - (uint)KeyCode.Minus);
        Assert.Equal(
            (uint)Diligent.Shell.KeyCode.Pause - (uint)Diligent.Shell.KeyCode.CapsLock,
            (uint)KeyCode.Pause - (uint)KeyCode.CapsLock);
        Assert.Equal(
            (uint)Diligent.Shell.KeyCode.KeypadDecimal - (uint)Diligent.Shell.KeyCode.Keypad0,
            (uint)KeyCode.KeypadDecimal - (uint)KeyCode.Keypad0);
        Assert.Equal(
            (uint)Diligent.Shell.KeyCode.RightGui - (uint)Diligent.Shell.KeyCode.LeftCtrl,
            (uint)KeyCode.RightSuper - (uint)KeyCode.LeftCtrl);
    }

    [Fact]
    public void ThePadsDirectionsAndUnlistedButtonsAreNoKeystrokes()
    {
        Assert.True(GuiInputBridge.MapPadButton(
            Diligent.Shell.GamepadButton.North, out PadButton pad));
        Assert.Equal(PadButton.North, pad);
        Assert.True(GuiInputBridge.MapPadButton(Diligent.Shell.GamepadButton.Back, out pad));
        Assert.Equal(PadButton.Back, pad);
        Assert.False(GuiInputBridge.MapPadButton(Diligent.Shell.GamepadButton.DPadUp, out pad));
        Assert.False(GuiInputBridge.MapPadButton(Diligent.Shell.GamepadButton.Guide, out pad));
    }

    [Fact]
    public void AWheelLandsWhereThePointerLastWasWithItsDeltaAndModifiers()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Node child = BridgeFixtures.NewPanel(new Float2(10.0f, 10.0f), new Float2(50.0f, 50.0f));
        root.AddChild(child);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        int wheels = 0;
        Float2 delta = new Float2(0.0f, 0.0f);
        uint mods = 0;
        _ = child.AddEventListener(EventType.MouseWheel, e =>
        {
            wheels++;
            delta = ((WheelEvent)e).Delta;
            mods = ((WheelEvent)e).Modifiers;
        });

        _ = bridge.Dispatch(BridgeFixtures.MouseMove(20.0f, 20.0f));
        Diligent.Shell.InputEvent wheel = new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.MouseWheel,

            // The delta, not a place.
            X = 0.0f,
            Y = -3.0f,
            Modifiers = Diligent.Shell.KeyModifiers.LeftShift,
        };

        _ = bridge.Dispatch(wheel);
        Assert.Equal(1, wheels);
        Assert.True(BridgeFixtures.Near(delta.Y, -3.0f));
        Assert.True((mods & Events.KeyModShift) != 0);

        // Away from it: the wheel follows.
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(150.0f, 150.0f));
        _ = bridge.Dispatch(wheel);
        Assert.Equal(1, wheels);
    }

    [Fact]
    public void ClearingTheContentFitPassesPositionsThroughAgain()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        ContentFit fit = new ContentFit(
            new Rectangle(0.0f, 0.0f, 400.0f, 400.0f),
            new Float2(200.0f, 200.0f),
            FitMode.Stretch);

        bridge.SetContentFit(fit);
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(40.0f, 40.0f));
        Assert.True(BridgeFixtures.Near(root.EventDispatcher.MousePosition.X, 20.0f));
        bridge.ClearContentFit();
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(40.0f, 40.0f));
        Assert.True(BridgeFixtures.Near(root.EventDispatcher.MousePosition.X, 40.0f));
    }

    [Fact]
    public void AStickPushedFromRestShortOfHalfWayHoldsNothing()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        EventDispatcher d = root.EventDispatcher;
        GuiInputBridge bridge = new GuiInputBridge(d);

        // Between release and press.
        Assert.True(bridge.Dispatch(
            BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftX, 0.45f)));
        Assert.False(d.IsHoldingDirection);
        _ = bridge.Dispatch(BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftX, 0.6f));
        Assert.True(d.IsHoldingDirection);

        // Not a stick the GUI reads.
        Diligent.Shell.InputEvent trigger =
            BridgeFixtures.Stick(Diligent.Shell.GamepadAxis.LeftTrigger, 1.0f);
        Assert.False(bridge.Dispatch(trigger));
    }

    [Fact]
    public void ACursorTheShellLacksTakesTheNearestItHas()
    {
        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        UIWidget grab = new UIWidget
        {
            Size = new Float2(100.0f, 100.0f),
            Cursor = Cursor.Grab,
        };

        root.AddChild(grab);
        UIWidget help = new UIWidget
        {
            Position = new Float2(100.0f, 0.0f),
            Size = new Float2(100.0f, 100.0f),
            Cursor = Cursor.Help,
        };

        root.AddChild(help);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        MockMouse mouse = new MockMouse();
        bridge.SetCursorTarget(mouse);
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(50.0f, 50.0f));

        // No grab cursor: the move one.
        Assert.Equal(Diligent.Shell.CursorType.Move, mouse.Cursor);
        _ = bridge.Dispatch(BridgeFixtures.MouseMove(150.0f, 50.0f));

        // No help cursor.
        Assert.Equal(Diligent.Shell.CursorType.Default, mouse.Cursor);
    }

    [Fact]
    public void ABindingInAnotherSetThanTheOneNamedIsNotMade()
    {
        Diligent.Input.InputMap map = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet gameplay = new Diligent.Input.ActionSet
        {
            Name = "Gameplay",
        };

        Diligent.Input.InputAction action = new Diligent.Input.InputAction
        {
            Name = "Back",
        };

        Diligent.Input.Binding escape = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.Key,
            Code = (uint)Diligent.Shell.KeyCode.Escape,
        };

        action.Bindings.Add(escape);
        gameplay.Actions.Add(action);
        map.Sets.Add(gameplay);

        SceneRoot root = BridgeFixtures.NewScene(200.0f, 200.0f);
        Assert.Equal(
            0u,
            Keymaps.BindFromInputMap(
                root.Context.Keymap,
                map,
                [new InputMapCommand("Back", "back", string.Empty, "Menu")]));
        Assert.Equal(
            1u,
            Keymaps.BindFromInputMap(
                root.Context.Keymap, map, [new InputMapCommand("Back", "back")]));
    }

    /// A right drag in a viewport locks the pointer (relative mode, hidden), and the platform
    /// still moves the position it reports. Polled as it was, the GUI hovered the panels under the
    /// hidden pointer and the release brought up the context menu of whichever lay there (the
    /// hierarchy beside the viewport).
    [Fact]
    public void WhileThePointerIsLockedTheGuiKeepsItWhereTheLockBegan()
    {
        SceneRoot root = BridgeFixtures.NewScene(400.0f, 200.0f);

        // The hierarchy.
        Node beside = BridgeFixtures.NewPanel(
            new Float2(0.0f, 0.0f), new Float2(200.0f, 200.0f));

        // The viewport.
        Node view = BridgeFixtures.NewPanel(
            new Float2(200.0f, 0.0f), new Float2(200.0f, 200.0f));

        root.AddChild(beside);
        root.AddChild(view);
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);
        int besideEntered = 0;
        int besideMenus = 0;
        int viewReleases = 0;
        _ = beside.AddEventListener(EventType.MouseEnter, e => besideEntered++);
        _ = beside.AddEventListener(EventType.ContextMenu, e => besideMenus++);
        _ = view.AddEventListener(EventType.MouseUp, e => viewReleases++);

        MockMouse mouse = new MockMouse
        {
            // The right button goes down over the viewport.
            At = new Float2(300.0f, 100.0f),
            RightPressed = true,
            RightDown = true,
        };

        bridge.PumpDevices(mouse, null, null);
        mouse.RightPressed = false;

        // Locked; the hidden pointer is dragged left over the hierarchy.
        mouse.Relative = true;
        foreach (float x in (float[])[250.0f, 150.0f, 50.0f])
        {
            mouse.At = new Float2(x, 100.0f);
            bridge.PumpDevices(mouse, null, null);
        }

        Assert.Equal(0, besideEntered);

        // Released there, still locked.
        mouse.RightDown = false;
        mouse.RightReleased = true;
        bridge.PumpDevices(mouse, null, null);
        Assert.Equal(0, besideMenus);
        Assert.Equal(1, viewReleases);

        // Unlocked, the pointer is the platform's again.
        mouse.RightReleased = false;
        mouse.Relative = false;
        bridge.PumpDevices(mouse, null, null);
        Assert.Equal(1, besideEntered);
    }
}
