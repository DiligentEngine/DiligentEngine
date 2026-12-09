namespace Diligent.GUI;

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

internal static partial class AccessibilityDetail
{
}

/// One node of the tree, as the bridge sees it.
public partial class AccessNode
{
}

/// What changed in one root's tree since the last update.
public partial class AccessTreeUpdate
{
}

/// An action a platform asks of a node (a screen reader's "press", a value typed into it).
public partial class AccessActionRequest
{
}

/// The host's side: a platform adapter, or a stand-in (GUISandbox's --narrate).
public interface IAccessibilityBridge
{
}
