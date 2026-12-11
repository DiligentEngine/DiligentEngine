using System;
using System.Text;

namespace Diligent.GUI;

// Button prompts. A `prompt` element names an action (and, if it likes, its set) of the game's
// InputMap and shows the control that does it for the input kind in use: a pad's button while a
// pad plays, a key or a mouse button under the keyboard or the pointer, else any binding the
// action has, else nothing. It reads the map the game runs, after the player's rebinding, through
// the host's InputPrompts (an ActionRuntime: its map and its enabled sets, the highest priority
// first), labels the binding with Diligent.Input's BindingNames, and follows the input kind and
// the bindings as they change. Every reference names an action's first binding whatever the
// device; this one asks the device.
//
// No glyph table in code: a prompt shows its binding to the sheet as attributes, `binding` (the
// label's words, lower case, joined by dashes: `pad-south`, `space`, `mouse-left`) and `kind`
// (`pad`, `keyboard`, `pointer`), so a game's sheet draws its own glyphs
// (`prompt[binding="pad-south"] { background-image: url(...) }`), the text label its fallback.
//
// THE SERVICE IS AN OBJECT, NOT A POINTER. The Beef put the InputPrompts on the GUI as a `void*`
// and cast it back; GUIContext holds an object here, so Install hands over `this` and Refresh asks
// for it `as InputPrompts`. The looseness is the same (neither side names the other's types) with
// the cast checked.

/// Where a GUI's prompts and the game's bindings meet: the names the Beef wrote as free functions.
public static class Prompts
{
    /// The key a GUI's InputPrompts is found under (GUIContext.GetService).
    public const string InputPromptsService = "gamekit.input-prompts";

    /// A binding as a sheet names it: its label's words, lower case, joined by dashes ("Pad South"
    /// becomes `pad-south`), appended to `outText`.
    public static void BindingToken(Diligent.Input.Binding binding, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        StringBuilder label = new StringBuilder();
        Diligent.Input.BindingNames.DescribeBinding(binding, label);
        for (int i = 0; i < label.Length; i++)
        {
            char c = label[i];
            _ = outText.Append((c == ' ')
                ? '-'
                : (((c >= 'A') && (c <= 'Z')) ? (char)((c - 'A') + 'a') : c));
        }
    }
}

/// What a GUI's prompts read the game's bindings through: the host's ActionRuntime (its map after
/// the player's rebinding, its enabled sets). The host installs it on the GUI and tells it when
/// the bindings change (a rebinding saved). The runtime is borrowed.
public sealed class InputPrompts
{
    private readonly Observable m_changed = new Observable();

    private Diligent.Input.ActionRuntime? m_runtime;

    public void SetRuntime(Diligent.Input.ActionRuntime? runtime)
    {
        m_runtime = runtime;
        m_changed.Notify();
    }

    /// The runtime's map or enabled sets changed: every prompt reads them again.
    public void NotifyBindingsChanged() => m_changed.Notify();

    /// Makes it the one `gui`'s prompts read. It must outlive that.
    public void Install(GUIContext gui)
    {
        ArgumentNullException.ThrowIfNull(gui);

        gui.SetService(Prompts.InputPromptsService, this);
    }

    public static void Uninstall(GUIContext gui)
    {
        ArgumentNullException.ThrowIfNull(gui);

        gui.SetService(Prompts.InputPromptsService, null);
    }

    /// The GUI's input kind as Diligent.Input names it (the reverse of GUI.Shell's bridge, which
    /// passes the tracker's kind to the GUI).
    public static Diligent.Input.InputKind ToInputKind(InputKind kind) => kind switch
    {
        InputKind.Keyboard => Diligent.Input.InputKind.Keyboard,
        InputKind.Pad => Diligent.Input.InputKind.Pad,
        _ => Diligent.Input.InputKind.Pointer,
    };

    /// The binding to show for `action`, in `set`, for input of `kind`: Diligent.Input's
    /// ShownBinding.For, the one a script's `Input.Describe` names too. A read a binding follows.
    public Diligent.Input.Binding? Find(string action, string set, InputKind kind)
    {
        m_changed.Track();
        if (m_runtime == null)
        {
            return null;
        }

        return Diligent.Input.ShownBinding.For(m_runtime, action, set, ToInputKind(kind));
    }
}

/// Shows the control that does an action, for the input kind in use.
[GuiReflect(true)]
public partial class Prompt : Label
{
    /// Its action or set changed.
    private readonly Observable m_inputs = new Observable();

    private string m_action = string.Empty;
    private string m_set = string.Empty;
    private string m_binding = string.Empty;
    private string m_kind = string.Empty;

    public Prompt()
    {
        Tag = "prompt";

        // The GUI it is in, its action, the input kind, the bindings.
        _ = Bind(Refresh);
    }

    /// The action it shows the binding of (markup's and a sheet's `action`).
    [GuiProperty("action")]
    public string ActionName
    {
        get => m_action;
        set
        {
            m_action = value ?? string.Empty;
            m_inputs.Notify();
        }
    }

    /// The set it reads the action in (empty: the highest-priority enabled set that has it).
    [GuiProperty("set")]
    public string Set
    {
        get => m_set;
        set
        {
            m_set = value ?? string.Empty;
            m_inputs.Notify();
        }
    }

    /// The binding shown, as a sheet names it (`pad-south`): empty when none is shown. What a
    /// sheet's [binding=...] reads (glyphs are the sheet's).
    [GuiProperty("binding")]
    public string BindingName => m_binding;

    /// The kind of the binding shown (`pad`, `keyboard`, `pointer`): empty when none is shown.
    /// What a sheet's [kind=...] reads.
    [GuiProperty("kind")]
    public string BindingKind => m_kind;

    private void Refresh()
    {
        m_inputs.Track();
        SceneRoot? root = ObserveSceneRoot();
        Diligent.Input.Binding? binding = null;
        if (root != null)
        {
            InputKind kind = root.EventDispatcher.ObserveInputKind();
            if (root.Context.GetService(Prompts.InputPromptsService) is InputPrompts prompts)
            {
                binding = prompts.Find(m_action, m_set, kind);
            }
        }

        Observer.Untracked(() =>
        {
            StringBuilder token = new StringBuilder();
            string kindName = string.Empty;
            StringBuilder label = new StringBuilder();
            if (binding.HasValue)
            {
                Prompts.BindingToken(binding.Value, token);
                kindName = Diligent.Input.InputKindNames.Name(Diligent.Input.ShownBinding.KindOf(binding.Value));
                Diligent.Input.BindingNames.DescribeBinding(binding.Value, label);
            }

            Text = label.ToString();
            string tokenText = token.ToString();
            if (!string.Equals(tokenText, m_binding, StringComparison.Ordinal)
                || !string.Equals(kindName, m_kind, StringComparison.Ordinal))
            {
                m_binding = tokenText;
                m_kind = kindName;

                // A sheet's [binding=...] and [kind=...] read it.
                MarkStyleDirty(false);
            }
        });
    }
}
