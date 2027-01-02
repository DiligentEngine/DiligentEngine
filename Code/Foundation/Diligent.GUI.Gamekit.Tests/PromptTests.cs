namespace Diligent.GUI.Gamekit.Tests;

using System;
using System.Text;
using Diligent.Input;
using Xunit;
using InputKind = Diligent.GUI.InputKind;

/// What the prompt tests build bindings and sets with.
internal static class PromptFixtures
{
    public static Binding Key(Diligent.Shell.KeyCode key) => new Binding
    {
        Source = BindingSource.Key,
        Code = (uint)key,
    };

    public static Binding Pad(Diligent.Shell.GamepadButton button) => new Binding
    {
        Source = BindingSource.GamepadButton,
        Code = (uint)button,
    };

    /// A set `name` of `priority` with one action `action` bound to `bindings`.
    public static ActionSet Set(string name, int priority, string action,
        ReadOnlySpan<Binding> bindings)
    {
        ActionSet set = new ActionSet
        {
            Name = name,
            Priority = priority,
        };

        InputAction a = new InputAction
        {
            Name = action,
        };

        foreach (Binding binding in bindings)
        {
            a.Bindings.Add(binding);
        }

        set.Actions.Add(a);
        return set;
    }

    public static ActionSet Set(string name, int priority, string action, Binding binding) =>
        Set(name, priority, action, new[] { binding });

    public static ActionSet Set(string name, int priority, string action, Binding first,
        Binding second) => Set(name, priority, action, new[] { first, second });
}

/// A GUI with a "jump" prompt, reading a runtime whose Gameplay set binds jump to Space and South.
internal sealed class PromptBed
{
    public PromptBed()
    {
        Root = GamekitFixtures.NewScene();
        InputMap map = new InputMap();
        map.Sets.Add(PromptFixtures.Set("Gameplay", 0, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.Space),
            PromptFixtures.Pad(Diligent.Shell.GamepadButton.South)));

        Runtime.SetMap(map);
        Prompts.SetRuntime(Runtime);
        Prompts.Install(Root.Context);
        Prompt.ActionName = "jump";
        Root.AddChild(Prompt);
        Frame();
    }

    public SceneRoot Root { get; }

    public Prompt Prompt { get; } = new Prompt();

    public ActionRuntime Runtime { get; } = new ActionRuntime();

    public InputPrompts Prompts { get; } = new InputPrompts();

    public void Frame() => Root.Context.Update(TimeSpan.Zero);

    public void Kind(InputKind kind)
    {
        Root.EventDispatcher.InputKind = kind;
        Frame();
    }
}

/// Button prompts: a prompt shows the binding of its action for the input kind in use, from the
/// game's runtime after its rebinding and in its enabled sets by priority, labelled by
/// Diligent.Input's names, with `binding` and `kind` for a sheet's glyphs, and follows the input
/// kind and the bindings as they change.
///
/// ALL SEVEN CASES OF THE BEEF SUITE.
///
/// INPUTKIND IS TWO TYPES HERE, Diligent.GUI's and Diligent.Input's, and this file is inside
/// Diligent.GUI's namespace, so the bare name is the GUI's: a kind read off a BINDING is the input
/// module's and is written out in full. The fifth name the port has had to disambiguate.
public class PromptTests
{
    [Fact]
    public void TheBindingForTheInputKindInUseLabelledWithItsBindingAndKindForTheSheet()
    {
        PromptBed bed = new PromptBed();

        // The GUI starts on the keys.
        Assert.Equal("Space", bed.Prompt.Text);
        Assert.Equal("space", bed.Prompt.BindingName);
        Assert.Equal("keyboard", bed.Prompt.BindingKind);

        bed.Kind(InputKind.Pad);
        Assert.Equal("Pad South", bed.Prompt.Text);
        Assert.Equal("pad-south", bed.Prompt.BindingName);
        Assert.Equal("pad", bed.Prompt.BindingKind);

        // A mouse user reads the keys and buttons.
        bed.Kind(InputKind.Pointer);
        Assert.Equal("space", bed.Prompt.BindingName);
    }

    [Fact]
    public void ASheetDrawsTheGlyphByTheBindingItShows()
    {
        PromptBed bed = new PromptBed();
        StyleManager styles = new StyleManager();
        GamekitFixtures.UseSheet(styles,
            "prompt { opacity: 1; } prompt[binding=\"pad-south\"] { opacity: 0.5; }"
            + " prompt[kind=\"keyboard\"] { opacity: 0.75; }");

        styles.ApplyTree(bed.Root);
        Assert.True(GamekitFixtures.Near(bed.Prompt.Alpha, 0.75f));
        bed.Kind(InputKind.Pad);
        styles.ApplyTree(bed.Root);
        Assert.True(GamekitFixtures.Near(bed.Prompt.Alpha, 0.5f));
    }

    [Fact]
    public void ARebindingTheHostAnnouncesShowsWithoutABindingOfTheKindAnyWithoutOneNothing()
    {
        PromptBed bed = new PromptBed();
        bed.Kind(InputKind.Pad);
        InputMap rebound = new InputMap();
        rebound.Sets.Add(PromptFixtures.Set("Gameplay", 0, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.Space),
            PromptFixtures.Pad(Diligent.Shell.GamepadButton.North)));

        bed.Runtime.SetMap(rebound);
        bed.Prompts.NotifyBindingsChanged();
        bed.Frame();
        Assert.Equal("pad-north", bed.Prompt.BindingName);

        InputMap keysOnly = new InputMap();
        keysOnly.Sets.Add(PromptFixtures.Set("Gameplay", 0, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.E)));

        bed.Runtime.SetMap(keysOnly);
        bed.Prompts.NotifyBindingsChanged();
        bed.Frame();

        // A pad in hand, but the action has only a key.
        Assert.Equal("e", bed.Prompt.BindingName);

        bed.Prompt.ActionName = "fly";
        bed.Frame();
        Assert.Empty(bed.Prompt.Text);
        Assert.Empty(bed.Prompt.BindingName);
    }

    [Fact]
    public void TheHighestPriorityEnabledSetThatHasTheActionOrTheSetNamed()
    {
        PromptBed bed = new PromptBed();
        InputMap map = new InputMap();
        map.Sets.Add(PromptFixtures.Set("Gameplay", 0, "confirm",
            PromptFixtures.Key(Diligent.Shell.KeyCode.E)));

        map.Sets.Add(PromptFixtures.Set("Menu", 10, "confirm",
            PromptFixtures.Key(Diligent.Shell.KeyCode.Return)));

        bed.Runtime.SetMap(map);
        bed.Prompts.NotifyBindingsChanged();
        bed.Prompt.ActionName = "confirm";
        bed.Frame();
        Assert.Equal("return", bed.Prompt.BindingName);

        bed.Runtime.DisableSet("Menu");
        bed.Prompts.NotifyBindingsChanged();
        bed.Frame();
        Assert.Equal("e", bed.Prompt.BindingName);

        // Named: read there, enabled or not.
        bed.Prompt.Set = "Menu";
        bed.Frame();
        Assert.Equal("return", bed.Prompt.BindingName);
    }

    [Fact]
    public void NoneUntilTheHostInstallsItsPromptsFromMarkupByAction()
    {
        SceneRoot root = GamekitFixtures.NewScene();
        ElementTypes.RegisterGuiElements();
        GamekitElements.Register();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        Node? made = loader.LoadFromString("<Prompt action=\"jump\"/>");
        Assert.NotNull(made);
        Prompt? prompt = made as Prompt;
        Assert.NotNull(prompt);
        Assert.Equal("jump", prompt.ActionName);
        root.AddChild(prompt);
        root.Context.Update(TimeSpan.Zero);
        Assert.Empty(prompt.BindingName);

        ActionRuntime runtime = new ActionRuntime();
        InputMap map = new InputMap();
        map.Sets.Add(PromptFixtures.Set("Gameplay", 0, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.Space)));

        runtime.SetMap(map);
        InputPrompts prompts = new InputPrompts();
        prompts.SetRuntime(runtime);

        // Installed later: the prompt follows.
        prompts.Install(root.Context);
        root.Context.Update(TimeSpan.Zero);
        Assert.Equal("space", prompt.BindingName);

        InputPrompts.Uninstall(root.Context);
        root.Context.Update(TimeSpan.Zero);
        Assert.Empty(prompt.BindingName);
    }

    [Fact]
    public void ABindingsTokenIsItsLabelLowerCaseDashedAndItsKindFollowsItsSource()
    {
        Binding mouse = new Binding
        {
            Source = BindingSource.MouseButton,
            Code = (uint)Diligent.Shell.MouseButton.Left,
        };

        StringBuilder token = new StringBuilder();
        Prompts.BindingToken(mouse, token);
        Assert.Equal("mouse-left", token.ToString());
        Assert.Equal(Diligent.Input.InputKind.Keyboard, ShownBinding.KindOf(mouse));

        Binding touch = new Binding
        {
            Source = BindingSource.TouchButton,
        };

        Assert.Equal(Diligent.Input.InputKind.Pointer, ShownBinding.KindOf(touch));

        Binding stick = new Binding
        {
            Source = BindingSource.GamepadStick,
        };

        Assert.Equal(Diligent.Input.InputKind.Pad, ShownBinding.KindOf(stick));
        _ = token.Clear();
        Prompts.BindingToken(stick, token);
        Assert.Equal("left-stick", token.ToString());
    }

    [Fact]
    public void FindHasNothingWithoutARuntimeAnActionOrABinding()
    {
        InputPrompts prompts = new InputPrompts();

        // No runtime.
        Assert.False(prompts.Find("jump", "", InputKind.Keyboard).HasValue);

        ActionRuntime runtime = new ActionRuntime();
        InputMap map = new InputMap();
        map.Sets.Add(PromptFixtures.Set("Gameplay", 0, "idle", ReadOnlySpan<Binding>.Empty));
        map.Sets.Add(PromptFixtures.Set("Gameplay2", 0, "jump",
            PromptFixtures.Pad(Diligent.Shell.GamepadButton.West)));

        runtime.SetMap(map);
        prompts.SetRuntime(runtime);

        // No action.
        Assert.False(prompts.Find("", "", InputKind.Keyboard).HasValue);

        // An action with no binding.
        Assert.False(prompts.Find("idle", "", InputKind.Keyboard).HasValue);

        // Not in the set named.
        Assert.False(prompts.Find("jump", "Elsewhere", InputKind.Pad).HasValue);

        // No key: its first, the pad's.
        Binding? found = prompts.Find("jump", "", InputKind.Keyboard);
        Assert.True(found.HasValue);
        Assert.Equal(BindingSource.GamepadButton, found.Value.Source);
    }

    [Fact]
    public void AnEqualPrioritySetLaterInTheMapDoesNotWin()
    {
        InputPrompts prompts = new InputPrompts();
        ActionRuntime runtime = new ActionRuntime();
        InputMap map = new InputMap();
        map.Sets.Add(PromptFixtures.Set("First", 5, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.A)));

        map.Sets.Add(PromptFixtures.Set("Second", 5, "jump",
            PromptFixtures.Key(Diligent.Shell.KeyCode.B)));

        runtime.SetMap(map);
        prompts.SetRuntime(runtime);
        Binding? found = prompts.Find("jump", "", InputKind.Keyboard);
        Assert.True(found.HasValue);
        Assert.Equal((uint)Diligent.Shell.KeyCode.A, found.Value.Code);
    }
}
