using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Core.Logging;

namespace Diligent.GUI;

// Which element types exist, and which one GUI may create.
//
// ElementTypes is the registry: type knowledge, so process wide. Any library adds its widgets by
// registering their reflected types once at start-up; an element type is a reflected Node type
// with a creator, under the tag markup names it by. A tag another type already holds is refused,
// loudly, because the alternative is markup silently making the wrong widget.
//
// ElementSet is what ONE GUI may create from those: every registered type by default, including
// ones registered later, or only the tags it allows, with aliases of its own. A GUI holds one, so
// two GUIs in one process can offer different elements, as a mod's markup limited to a few.
//
// REGISTERGUIELEMENTS IS ElementTypes.RegisterGuiElements, where the Beef had a free function and
// a file-static flag in a `static { }` block. It names all forty of the GUI's own widgets, so it
// lands with the last of them; a host registers its own beside it.

/// The process-wide registry of element types.
public static partial class ElementTypes
{
    /// The registered types, in registration order. Their tables are static: nothing here owns
    /// them.
    private static readonly List<GuiTypeInfo> s_elements = [];

    /// Guards the table: a module registers its elements wherever it is first needed, so two
    /// registrations, or one beside a lookup, can land at once. The Beef registered from one
    /// thread and read from one thread; a C# host has no such guarantee, and a lookup walking
    /// the list while another thread adds to it sees a torn table.
    private static readonly Lock s_gate = new Lock();

    private static bool s_guiElementsRegistered;

    /// Registers the GUI's own widgets as element types, once (again: nothing), so markup and
    /// scripts can make them. A library registers its own beside this, at start-up.
    public static void RegisterGuiElements()
    {
        lock (s_gate)
        {
            if (s_guiElementsRegistered)
            {
                return;
            }
        }

        GuiTypeInfo[] elements =
        [
            Label.StaticGuiType, Button.StaticGuiType, CheckBox.StaticGuiType,
            RadioButton.StaticGuiType, Slider.StaticGuiType, ProgressBar.StaticGuiType,
            TextField.StaticGuiType, Panel.StaticGuiType, ScrollView.StaticGuiType,
            Diligent.GUI.Image.StaticGuiType, ListBox.StaticGuiType, Window.StaticGuiType,
            ComboBox.StaticGuiType, RichText.StaticGuiType, TextArea.StaticGuiType,
            ToggleSwitch.StaticGuiType, Separator.StaticGuiType, Spacer.StaticGuiType,
            NumberField.StaticGuiType, EditableLabel.StaticGuiType, Expander.StaticGuiType,
            Tab.StaticGuiType, TabBar.StaticGuiType, TabPage.StaticGuiType,
            TabView.StaticGuiType, Menu.StaticGuiType, MenuItem.StaticGuiType,
            MenuSeparator.StaticGuiType, MenuBar.StaticGuiType, ScrollBar.StaticGuiType,
            MessageBox.StaticGuiType, Splitter.StaticGuiType, ColorSwatch.StaticGuiType,
            ColorPicker.StaticGuiType, ToastHost.StaticGuiType, ListView.StaticGuiType,
            TreeView.StaticGuiType, TreeItem.StaticGuiType, TableView.StaticGuiType,
            TableItem.StaticGuiType,
        ];

        lock (s_gate)
        {
            if (s_guiElementsRegistered)
            {
                return;
            }

            foreach (GuiTypeInfo type in elements)
            {
                _ = RegisterLocked(type);
            }

            // AFTER the list is filled, not before: a thread that saw the flag early took an
            // element set with half the widgets in it, and markup naming one of the rest made
            // nothing (Editor.App.Tests found it).
            s_guiElementsRegistered = true;
        }
    }

    /// Registers `type` as an element under its tag. False, with an error logged, when it is not
    /// a Node type, has no creator, or its tag is another type's.
    public static bool Register(GuiTypeInfo type)
    {
        ArgumentNullException.ThrowIfNull(type);

        lock (s_gate)
        {
            return RegisterLocked(type);
        }
    }

    /// Takes `type` out, as a library unloading does: markup can no longer create it.
    public static void Unregister(GuiTypeInfo type)
    {
        lock (s_gate)
        {
            _ = s_elements.Remove(type);
        }
    }

    /// The element type under `tag`, or null.
    public static GuiTypeInfo? Find(ReadOnlySpan<char> tag)
    {
        lock (s_gate)
        {
            foreach (GuiTypeInfo element in s_elements)
            {
                if (tag.Equals(element.Tag, StringComparison.Ordinal))
                {
                    return element;
                }
            }
        }

        return null;
    }

    /// The tag `type` registers under: its reflected tag, else its type name.
    public static string TagOf(GuiTypeInfo type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return type.Tag;
    }

    /// Every registered element type, in registration order.
    public static void ForEach(ElementTypeVisitor visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        // A copy, so a visitor that registers or unregisters does not walk the list it changes
        // and does not deadlock on the gate.
        GuiTypeInfo[] snapshot;
        lock (s_gate)
        {
            snapshot = [.. s_elements];
        }

        foreach (GuiTypeInfo element in snapshot)
        {
            visit(element.Tag, element);
        }
    }

    private static bool RegisterLocked(GuiTypeInfo type)
    {
        string tag = TagOf(type);
        if (!typeof(Node).IsAssignableFrom(type.Type) || !type.CanCreate)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"GUI: '{tag}' is not an element type: a reflected Node type with a creator");
            return false;
        }

        foreach (GuiTypeInfo element in s_elements)
        {
            if (element.Tag != tag)
            {
                continue;
            }

            if (element == type)
            {
                // Registered already.
                return true;
            }

            GlobalLogger.Log(LogLevel.Error,
                $"GUI: the element tag '{tag}' is taken by another type "
                + $"({element.Type.FullName}); not registered");
            return false;
        }

        s_elements.Add(type);
        return true;
    }

}

/// What ForEach is given for each registered element type.
public delegate void ElementTypeVisitor(string tag, GuiTypeInfo type);

/// What one GUI may create: every registered element type, or only the tags it allows, under
/// aliases of its own. A class: it owns its lists; Set copies another deeply.
public partial class ElementSet
{
    private readonly List<string> m_allowed = [];
    private readonly List<AliasEntry> m_aliases = [];

    private bool m_all = true;

    /// Every registered element type, now and later.
    public static ElementSet All() => new ElementSet();

    /// Only the tags allowed with Allow, which is none yet.
    public static ElementSet None() => new ElementSet { m_all = false };

    /// Makes this a copy of `other`.
    public void Set(ElementSet other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_all = other.m_all;
        m_allowed.Clear();
        m_allowed.AddRange(other.m_allowed);
        m_aliases.Clear();
        foreach (AliasEntry alias in other.m_aliases)
        {
            Alias(alias.Alias, alias.Tag);
        }
    }

    /// Allows `tag`, a registered element's tag, in a set made with None.
    public void Allow(ReadOnlySpan<char> tag) => m_allowed.Add(new string(tag));

    /// `alias` creates what `tag` does, allowed where `tag` is.
    public void Alias(ReadOnlySpan<char> alias, ReadOnlySpan<char> tag) =>
        m_aliases.Add(new AliasEntry
        {
            Alias = new string(alias),
            Tag = new string(tag),
        });

    /// The element type `tag` names in this set, through an alias, or null when the set does not
    /// allow it or no such element is registered.
    ///
    /// THE ALIAS LOOP DOES NOT STOP AT THE FIRST MATCH, which is the Beef's and is kept: a later
    /// alias of the same name wins, and an alias whose target is itself another alias resolves
    /// through it only when that one was added LATER. Faithful rather than tidied, since markup
    /// in the wild may lean on it.
    public GuiTypeInfo? Resolve(ReadOnlySpan<char> tag)
    {
        string name = new string(tag);
        foreach (AliasEntry alias in m_aliases)
        {
            if (alias.Alias == name)
            {
                name = alias.Tag;
            }
        }

        if (!m_all)
        {
            bool allowed = false;
            foreach (string entry in m_allowed)
            {
                allowed = allowed || (entry == name);
            }

            if (!allowed)
            {
                return null;
            }
        }

        return ElementTypes.Find(name);
    }

    /// A new element of what `tag` names; null when the set does not allow it.
    public Node? Create(ReadOnlySpan<char> tag)
    {
        GuiTypeInfo? type = Resolve(tag);
        return type?.Create() as Node;
    }

    private partial class AliasEntry
    {
        public string Alias { get; set; } = string.Empty;

        public string Tag { get; set; } = string.Empty;
    }
}

/// A weak reference to an element of type T: it resolves to the element while that element lives
/// in its GUI, and to null once the element or its GUI is gone.
///
/// FOR CALLBACKS, TOOLS AND BINDINGS that must not keep a widget alive nor outlive it. The
/// collector does not make this redundant: a plain reference would keep a REMOVED widget alive and
/// hand it back as though it were still in the tree, and what the holder needs to know is that it
/// has gone. Empty for an element in no GUI.
public partial class Element<T>
    where T : Node
{
    private readonly ElementTable? m_table;
    private readonly uint m_slot;
    private readonly uint m_generation;

    public Element()
    {
    }

    public Element(T element)
    {
        ArgumentNullException.ThrowIfNull(element);

        Node.ElementRef elementRef = element.TakeElementRef();
        if (elementRef.Table != null)
        {
            m_table = elementRef.Table;
            m_slot = elementRef.Slot;
            m_generation = elementRef.Generation;
        }
    }

    public bool IsValid => Get() != null;

    public T? Get() => m_table?.Resolve(m_slot, m_generation) as T;
}
