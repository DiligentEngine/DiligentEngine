using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;
using Button = Diligent.GUI.Button;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The keys generated from the action registry: one binding per effective chord and alternate
/// (none for an action with no chord), run by the root through the registry (a disabled action
/// is not run), bound again on a rebind and on a registration; a focused widget's own binding of
/// the same keys first; and a set that is disposed leaving the keymap and the root as they were.
public class ActionShortcutsTests
{
    [Fact]
    public void OneBindingPerChordAndAlternateRunThroughTheRegistryBoundAgainOnARebindAndARegistration()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int saves = 0;
        int redos = 0;

        EditorActionDeclaration save = Declare("file.save", "Save", "ctrl-s");
        save.Execute = _ => saves++;
        Assert.True(actions.Register(save));

        EditorActionDeclaration redo = Declare("edit.redo", "Redo", "ctrl-shift-z");
        redo.AlternateShortcut = EditorShortcut.Of("ctrl-y");
        redo.Execute = _ => redos++;
        Assert.True(actions.Register(redo));

        // No chord.
        Assert.True(actions.Register(Declare("view.reset", "Reset Layout", string.Empty)));

        ShortcutsBed bed = new ShortcutsBed();
        int before = bed.Keymap.BindingCount;
        using ActionShortcuts shortcuts = new ActionShortcuts(bed.Keymap, bed.Root, actions);

        // Save, redo, redo's alternate.
        Assert.Equal(3, shortcuts.BoundCount);

        // An action with no chord has no key and no handler.
        Assert.Equal(before + 3, bed.Keymap.BindingCount);
        StringBuilder text = new StringBuilder();
        bed.Keymap.ShortcutText("view.reset", text);
        Assert.Equal(0, text.Length);
        Assert.False(bed.Root.HandlesCommand("view.reset"));

        _ = bed.Press(KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(1, saves);

        // The alternate runs it as the chord does.
        _ = bed.Press(KeyCode.Y, Events.KeyModCtrl);
        Assert.Equal(1, redos);
        _ = bed.Press(KeyCode.Z, Events.KeyModCtrl | Events.KeyModShift);
        Assert.Equal(2, redos);

        // S alone runs nothing.
        _ = bed.Press(KeyCode.S);
        Assert.Equal(1, saves);

        // A rebind moves the binding: the old chord is free, the new one runs it, once (the
        // earlier handler went with the earlier binding).
        Assert.True(actions.Rebind("file.save", EditorShortcut.Of("f2")).IsOk);
        Assert.Equal(3, shortcuts.BoundCount);
        Assert.Equal(before + 3, bed.Keymap.BindingCount);
        _ = bed.Press(KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(1, saves);
        _ = bed.Press(KeyCode.F2);
        Assert.Equal(2, saves);

        // Clearing an override unbinds; a registration with a chord binds.
        Assert.True(actions.Rebind("file.save", default).IsOk);
        Assert.Equal(2, shortcuts.BoundCount);
        Assert.False(bed.Root.HandlesCommand("file.save"));
        _ = bed.Press(KeyCode.F2);
        Assert.Equal(2, saves);

        int runs = 0;
        EditorActionDeclaration run = Declare("sim.run", "Simulate", "f5");
        run.Execute = _ => runs++;
        Assert.True(actions.Register(run));
        Assert.Equal(3, shortcuts.BoundCount);
        _ = bed.Press(KeyCode.F5);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void ADisabledActionIsNotRun()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int saves = 0;
        bool dirty = false;

        EditorActionDeclaration save = Declare("file.save", "Save", "ctrl-s");
        save.Enabled = _ => dirty;
        save.Execute = _ => saves++;
        Assert.True(actions.Register(save));

        ShortcutsBed bed = new ShortcutsBed();
        using ActionShortcuts shortcuts = new ActionShortcuts(bed.Keymap, bed.Root, actions);
        Assert.Equal(1, shortcuts.BoundCount);

        // The chord runs through the registry, which refuses an action that is not enabled.
        _ = bed.Press(KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(0, saves);
        dirty = true;
        _ = bed.Press(KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(1, saves);
    }

    [Fact]
    public void AFocusedWidgetsOwnBindingOfTheSameKeysRunsFirst()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int undos = 0;
        EditorActionDeclaration undo = Declare("edit.undo", "Undo", "ctrl-z");
        undo.Execute = _ => undos++;
        Assert.True(actions.Register(undo));

        ShortcutsBed bed = new ShortcutsBed();
        using ActionShortcuts shortcuts = new ActionShortcuts(bed.Keymap, bed.Root, actions);
        Assert.Equal(1, shortcuts.BoundCount);

        // A field of its own context with its own undo on the same keys.
        Button field = new Button { KeyContext = "field" };
        int own = 0;
        _ = field.OnCommand("field.undo", (ref CommandEvent command) => own++);
        Assert.True(bed.Keymap.Bind("ctrl-z", "field.undo", "field"));
        bed.Frame.AddChild(field);
        field.RequestFocus();
        _ = bed.Press(KeyCode.Z, Events.KeyModCtrl);
        Assert.Equal(1, own);
        Assert.Equal(0, undos);

        bed.Root.EventDispatcher.FocusNode = null;
        _ = bed.Press(KeyCode.Z, Events.KeyModCtrl);
        Assert.Equal(1, own);
        Assert.Equal(1, undos);

        // The GUI's own text field keeps Ctrl+Z for its undo the same way.
        TextField text = new TextField { Size = new Float2(100.0f, 20.0f) };
        bed.Frame.AddChild(text);
        text.RequestFocus();
        text.Text = "hello";
        _ = bed.Press(KeyCode.Z, Events.KeyModCtrl);
        Assert.Equal(1, undos);
    }

    [Fact]
    public void ASetThatIsDisposedTakesItsBindingsAndHandlers()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        int saves = 0;
        EditorActionDeclaration save = Declare("file.save", "Save", "ctrl-s");
        save.Execute = _ => saves++;
        Assert.True(actions.Register(save));

        ShortcutsBed bed = new ShortcutsBed();
        int before = bed.Keymap.BindingCount;
        using (ActionShortcuts shortcuts = new ActionShortcuts(bed.Keymap, bed.Root, actions))
        {
            Assert.Equal(1, shortcuts.BoundCount);
            Assert.Equal(before + 1, bed.Keymap.BindingCount);
            Assert.True(bed.Root.HandlesCommand("file.save"));
        }

        Assert.Equal(before, bed.Keymap.BindingCount);
        Assert.False(bed.Root.HandlesCommand("file.save"));
        _ = bed.Press(KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(0, saves);

        // A registration after it is gone reaches nobody. The Beef said "it would call into
        // freed memory"; here the set has simply let the registry go.
        Assert.True(actions.Register(Declare("file.exit", "Exit", "ctrl-q")));
        Assert.Equal(before, bed.Keymap.BindingCount);
    }

    private static EditorActionDeclaration Declare(string id, string label, string keys) =>
        new EditorActionDeclaration(id, label)
        {
            Shortcut = EditorShortcut.Of(keys),
            Execute = _ => { },
        };

    /// A GUI scene with a frame in it, its keys pressed as the keyboard presses them.
    private sealed class ShortcutsBed
    {
        internal ShortcutsBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            Root.AddChild(Frame);
        }

        internal SceneRoot Root { get; }

        internal Panel Frame { get; } = new Panel();

        internal Keymap Keymap => Root.Context.Keymap;

        internal bool Press(KeyCode key, uint modifiers = 0) =>
            Root.EventDispatcher.InjectKeyDown((uint)key, modifiers);
    }
}
