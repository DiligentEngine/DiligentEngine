using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The accessibility tree's model: an AccessNode for each widget a screen reader sees (a stable id,
// a role, a name, a description and a value, a number with its range, bounds in its root's space,
// states, children, the nodes that label, describe and are controlled by it, and the actions it
// takes), an AccessTreeUpdate with the nodes that changed (all of them, the first time) and the
// focus, and an AccessActionRequest a platform sends back. IAccessibilityBridge is the host's: it
// says whether anything listens and takes the updates and announcements; the GUI builds the tree
// only while it listens. The platform adapters are host work.
//
// A node, an update and a request own their text and lists, so each is a class with a deep Set.

/// What a node is to a screen reader. None: no node of its own (what it holds belongs to the
/// nearest ancestor that has one).
public enum AccessRole : byte
{
    None,
    Window,
    Dialog,
    Group,
    Label,
    Button,
    CheckBox,
    RadioButton,
    Switch,
    Slider,
    ProgressIndicator,
    SpinButton,
    TextInput,
    MultilineTextInput,
    ComboBox,
    List,
    ListItem,
    Tree,
    TreeItem,
    Table,

    /// A table's.
    Row,
    TabList,
    Tab,
    TabPanel,
    Menu,
    MenuBar,
    MenuItem,
    Separator,
    Image,
    ScrollView,
    ScrollBar,
    Count,
}

/// What a platform may ask of a node, one bit each in what it advertises.
public enum AccessAction : byte
{
    Focus,
    Activate,
    SetValue,
    Increment,
    Decrement,
    ScrollIntoView,
    Expand,
    Collapse,
}

/// How an announcement interrupts: after what is being read, or at once.
public enum AnnouncePriority : byte
{
    Polite,
    Assertive,
}

/// The states, the names and the questions about a role, which the Beef wrote as free functions in
/// a static block of its own.
public static class Accessibility
{
    // A node's states, one bit each. Constants, as they are combined and kept as a uint.
    public const uint AccessFocusable = 1 << 0;
    public const uint AccessFocused = 1 << 1;
    public const uint AccessDisabled = 1 << 2;
    public const uint AccessChecked = 1 << 3;

    /// Neither checked nor not: an indeterminate check box.
    public const uint AccessMixed = 1 << 4;
    public const uint AccessSelected = 1 << 5;
    public const uint AccessExpanded = 1 << 6;
    public const uint AccessCollapsed = 1 << 7;

    /// The user edits its value.
    public const uint AccessEditable = 1 << 8;

    /// An item scrolled out of view, its bounds estimated.
    public const uint AccessOffscreen = 1 << 9;

    /// An item view's item's node id: this bit, the view's key among the GUI's item views, and the
    /// item's key in its view. A node's own id is its element handle, which never sets it.
    public const ulong AccessItemIdBit = (ulong)1 << 63;

    /// The role's name as a type attribute, which markup's role and the inspector write.
    public static string AccessRoleName(AccessRole role) =>
        AccessibilityDetail.RoleNames[(int)role];

    /// The role a name means; false for one that is none.
    public static bool AccessRoleNamed(ReadOnlySpan<char> name, out AccessRole outRole)
    {
        for (int i = 0; i < (int)AccessRole.Count; i++)
        {
            if (name.Equals(AccessRoleName((AccessRole)i), StringComparison.Ordinal))
            {
                outRole = (AccessRole)i;
                return true;
            }
        }

        outRole = AccessRole.None;
        return false;
    }

    /// A role whose parts are no nodes of their own, such as a button's label or a slider's thumb:
    /// a screen reader reads it whole.
    public static bool IsLeafRole(AccessRole role) => role switch
    {
        AccessRole.Label
            or AccessRole.Button
            or AccessRole.CheckBox
            or AccessRole.RadioButton
            or AccessRole.Switch
            or AccessRole.Slider
            or AccessRole.ProgressIndicator
            or AccessRole.SpinButton
            or AccessRole.TextInput
            or AccessRole.MultilineTextInput
            or AccessRole.ComboBox
            or AccessRole.Tab
            or AccessRole.MenuItem
            or AccessRole.Separator
            or AccessRole.Image
            or AccessRole.Row
            or AccessRole.ScrollBar => true,
        _ => false,
    };

    public static uint AccessActionBit(AccessAction action) => (uint)1 << (int)action;

    public static bool IsAccessItemId(ulong id) => (id & AccessItemIdBit) != 0;
}

/// The names Accessibility keeps out of the public surface, one per role.
///
/// The Beef sized this array by AccessRole.Count, so ITS COMPILER refused a role without a name.
/// EveryRoleHasAName in the suite is that check, moved from the compiler to the tests; it is the
/// third such array in this port, after the style slots and the text editing commands.
internal static partial class AccessibilityDetail
{
    /// Each role's name, in role order.
    public static readonly string[] RoleNames =
    [
        "none", "window", "dialog", "group", "label", "button", "checkbox",
        "radio", "switch", "slider", "progress", "spinbutton", "textbox", "textarea",
        "combobox", "list", "listitem", "tree", "treeitem", "table", "row", "tablist",
        "tab", "tabpanel", "menu", "menubar", "menuitem", "separator", "image",
        "scrollview", "scrollbar",
    ];
}

/// One node of the tree, as the bridge sees it.
public partial class AccessNode
{
    /// Stable while the node lives: its GUI's element handle, or an item's id with
    /// AccessItemIdBit set.
    public ulong Id { get; set; }

    public AccessRole Role { get; set; } = AccessRole.None;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// A text's, or a number's as it shows.
    public string Value { get; set; } = string.Empty;

    public bool HasNumber { get; set; }

    public double Number { get; set; }

    public double Min { get; set; }

    public double Max { get; set; }

    public double Step { get; set; }

    /// In its window's pixels, which is its root's world space.
    public Rect Bounds { get; set; }

    // Where it stands among its own: an item's position, from 1, of how many there are (a list's
    // every item, though only some have nodes); a tree item's level, from 1; a table's rows and
    // columns, and a row's index, from 1. Zero means not said.
    public int PositionInSet { get; set; }

    public int SetSize { get; set; }

    public int Level { get; set; }

    public int RowCount { get; set; }

    public int ColumnCount { get; set; }

    public int RowIndex { get; set; }

    public uint States { get; set; }

    /// AccessActionBit of each action it takes.
    public uint Actions { get; set; }

    public List<ulong> Children { get; } = [];

    public List<ulong> LabelledBy { get; } = [];

    public List<ulong> DescribedBy { get; } = [];

    public List<ulong> Controls { get; } = [];

    /// Whether it has `state`, one of the Access state bits.
    public bool Has(uint state) => (States & state) != 0;

    public bool Takes(AccessAction action) =>
        (Actions & Accessibility.AccessActionBit(action)) != 0;

    /// Makes this a copy of `other`, its text and lists included.
    public void Set(AccessNode other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Id = other.Id;
        Role = other.Role;
        Name = other.Name;
        Description = other.Description;
        Value = other.Value;
        HasNumber = other.HasNumber;
        Number = other.Number;
        Min = other.Min;
        Max = other.Max;
        Step = other.Step;
        Bounds = other.Bounds;
        PositionInSet = other.PositionInSet;
        SetSize = other.SetSize;
        Level = other.Level;
        RowCount = other.RowCount;
        ColumnCount = other.ColumnCount;
        RowIndex = other.RowIndex;
        States = other.States;
        Actions = other.Actions;

        Children.Clear();
        Children.AddRange(other.Children);
        LabelledBy.Clear();
        LabelledBy.AddRange(other.LabelledBy);
        DescribedBy.Clear();
        DescribedBy.AddRange(other.DescribedBy);
        Controls.Clear();
        Controls.AddRange(other.Controls);
    }
}

/// What changed in one root's tree since the last update.
public partial class AccessTreeUpdate
{
    /// The root's node, which is its window.
    public ulong Root { get; set; }

    /// Every node of the tree: the first update, or one asked for.
    public bool Full { get; set; }

    public List<AccessNode> Nodes { get; } = [];

    /// The focused node, or the root.
    public ulong Focus { get; set; }

    public AccessNode? Find(ulong id)
    {
        foreach (AccessNode n in Nodes)
        {
            if (n.Id == id)
            {
                return n;
            }
        }

        return null;
    }

    /// Makes this a copy of `other`, its nodes included.
    public void Set(AccessTreeUpdate other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Root = other.Root;
        Full = other.Full;

        Nodes.Clear();
        foreach (AccessNode n in other.Nodes)
        {
            AccessNode copy = new AccessNode();
            copy.Set(n);
            Nodes.Add(copy);
        }

        Focus = other.Focus;
    }
}

/// An action a platform asks of a node: a screen reader's press, a value typed into it.
public partial class AccessActionRequest
{
    public ulong Target { get; set; }

    public AccessAction Action { get; set; } = AccessAction.Focus;

    /// SetValue's text.
    public string Text { get; set; } = string.Empty;

    public bool HasNumber { get; set; }

    /// SetValue's number.
    public double Number { get; set; }

    public void Set(AccessActionRequest other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Target = other.Target;
        Action = other.Action;
        Text = other.Text;
        HasNumber = other.HasNumber;
        Number = other.Number;
    }
}

/// The host's side: a platform adapter, or a stand-in.
public interface IAccessibilityBridge
{
    /// Whether anything listens, a screen reader running: the tree is built only then.
    bool IsListening { get; }

    /// A root's nodes that changed, once a frame, the whole tree the first time. The bridge keeps
    /// a copy of what it needs.
    void Update(AccessTreeUpdate update);

    /// Text to speak that no node holds, such as a score or a level loaded.
    void Announce(ReadOnlySpan<char> text, AnnouncePriority priority);
}
