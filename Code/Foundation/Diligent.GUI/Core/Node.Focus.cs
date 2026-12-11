namespace Diligent.GUI;

// What focus can land on, and the scopes that group what navigation moves between. A scope says
// what happens at its edge, remembers what was last focused inside it so coming back returns
// there, and may name the widget focus starts on.
//
// TWO BEEF HELPERS RETIRE ACROSS THIS WHOLE FILE. NodeDetail.ViewOf and NodeDetail.SetText existed
// because a Beef `String` field had to be allocated before it could hold anything, and most nodes
// set none of these texts, so the pair kept the field null until something was actually written
// and handed back an empty view meanwhile. A C# `string?` field costs a pointer either way, so
// `text ?? string.Empty` says all of it and the helpers have nothing left to do.
//
// THE REMEMBERED FOCUS IS HELD WEAKLY, and that is not about memory either: a scope must report
// that what it remembered is GONE rather than keep a removed widget alive and hand it back as
// though it were still there.

public partial class Node
{
    private bool m_focused;
    private bool m_focusVisible;
    private bool m_tabFocusable;
    private bool m_keepsFocus;
    private bool m_tabCaptures;
    private bool m_capturesAllKeys;
    private bool m_focusGroup;

    /// Where Tab reaches it; positive first, 0 in tree order, below 0 never.
    private int m_tabIndex;

    /// Focused descendants: one at most, though a count survives odd orders.
    private uint m_focusWithin;

    private NavScope m_navScope = NavScope.None;
    private string? m_defaultFocusId;
    private string? m_keyContext;

    /// Weak: resolved through the GUI's element table.
    private ElementRef m_rememberedFocus = new ElementRef();

    /// nav-up and the rest: an id, none, or auto, which is null until set.
    private readonly string?[] m_navOverrides = new string?[(int)NavOverride.Count];

    /// Optional hover-tooltip text: the dispatcher shows the nearest one up the parent chain from
    /// the hovered node, after a delay. Empty, the default, means none here.
    public virtual string TooltipText => string.Empty;

    /// Its tooltip takes the pointer: it holds while the pointer crosses into it, and a press
    /// inside it does not close it, as for a tooltip with a link or a button.
    public virtual bool IsTooltipInteractive => false;

    /// Whether Tab and Shift+Tab traversal can land on this node, which is distinct from click
    /// focus, which targets whatever is hit. Interactive widgets opt in; static nodes such as
    /// labels and layouts stay false.
    public bool TabFocusable
    {
        get => m_tabFocusable;
        set => m_tabFocusable = value;
    }

    /// Where Tab reaches it, which is CSS's and HTML's `tab-index`: a positive index before the
    /// rest, lowest first with a tie in tree order; 0, in tree order, the default; below 0, never
    /// by Tab, though a click, an arrow or code still focuses it.
    [GuiProperty("tab-index")]
    public int TabIndex
    {
        get => m_tabIndex;
        set => m_tabIndex = value;
    }

    /// Tab and Shift+Tab reach it as keys rather than moving focus, as for a code editor or a
    /// terminal; Ctrl+Tab and Ctrl+Shift+Tab move focus from it instead.
    [GuiProperty("tab-captures")]
    public bool TabCaptures
    {
        get => m_tabCaptures;
        set => m_tabCaptures = value;
    }

    /// While it has focus, every key is its own, as for a game in an editor's panel: the GUI runs
    /// no binding, moves no focus, backs out of nothing and takes no access key. One chord
    /// releases it, and it then hears the named event `keysreleased`.
    public bool CapturesAllKeys
    {
        get => m_capturesAllKeys;
        set => m_capturesAllKeys = value;
    }

    /// A press in it leaves the focus where it is, rather than moving it to what was pressed or
    /// clearing it, which is the web's prevented `mousedown`: a code editor's completion list,
    /// whose row a click picks while the editor keeps the keys. A focusable widget inside it still
    /// takes the focus.
    public bool KeepsFocus
    {
        get => m_keepsFocus;
        set => m_keepsFocus = value;
    }

    /// Its scope's kind: as set, or, for a focus group that sets none, wrap.
    public NavScope NavScope
    {
        get => ((m_navScope == NavScope.None) && m_focusGroup) ? NavScope.Wrap : m_navScope;
        set => m_navScope = value;
    }

    /// A focus group, such as a radio group, a tab strip or a toolbar: one Tab stop however many
    /// it holds, the member focused there last, else its `nav-default`, else its current one, else
    /// the first. The arrows move inside it, wrapping unless its `nav-scope` says otherwise.
    [GuiProperty("focus-group")]
    public bool FocusGroup
    {
        get => m_focusGroup;
        set => m_focusGroup = value;
    }

    /// Whether it is its group's current member, such as a checked radio or the selected tab:
    /// where Tab enters a focus group no one has focused in yet.
    public virtual bool IsCurrentInGroup => false;

    [GuiProperty("nav-default")]
    public string DefaultFocusId
    {
        get => m_defaultFocusId ?? string.Empty;
        set => m_defaultFocusId = value;
    }

    /// The key context this node declares for bindings, such as "menu" or "editor mode=insert": a
    /// binding's context predicate is matched against these along the focus path.
    [GuiProperty("key-context")]
    public string KeyContext
    {
        get => m_keyContext ?? string.Empty;
        set => m_keyContext = value;
    }

    /// What was last focused inside this scope; null once it is gone.
    public Node? RememberedFocus => m_rememberedFocus.Resolve();

    [GuiProperty("nav-scope")]
    public string NavScopeName
    {
        get => m_navScope switch
        {
            NavScope.Pass => "pass",
            NavScope.Wrap => "wrap",
            NavScope.Contain => "contain",
            _ => "none",
        };

        set => m_navScope = value switch
        {
            "pass" => NavScope.Pass,
            "wrap" => NavScope.Wrap,
            "contain" => NavScope.Contain,
            _ => NavScope.None,
        };
    }

    [GuiProperty("nav-up")]
    public string NavUp
    {
        get => GetNavOverride(NavOverride.Up);
        set => SetNavOverride(NavOverride.Up, value);
    }

    [GuiProperty("nav-down")]
    public string NavDown
    {
        get => GetNavOverride(NavOverride.Down);
        set => SetNavOverride(NavOverride.Down, value);
    }

    [GuiProperty("nav-left")]
    public string NavLeft
    {
        get => GetNavOverride(NavOverride.Left);
        set => SetNavOverride(NavOverride.Left, value);
    }

    [GuiProperty("nav-right")]
    public string NavRight
    {
        get => GetNavOverride(NavOverride.Right);
        set => SetNavOverride(NavOverride.Right, value);
    }

    [GuiProperty("nav-next")]
    public string NavNext
    {
        get => GetNavOverride(NavOverride.Next);
        set => SetNavOverride(NavOverride.Next, value);
    }

    [GuiProperty("nav-prev")]
    public string NavPrevious
    {
        get => GetNavOverride(NavOverride.Previous);
        set => SetNavOverride(NavOverride.Previous, value);
    }

    public void RememberFocus(Node focused)
    {
        System.ArgumentNullException.ThrowIfNull(focused);

        m_rememberedFocus = focused.TakeElementRef();
    }

    public string GetNavOverride(NavOverride which) =>
        m_navOverrides[(int)which] ?? string.Empty;

    public void SetNavOverride(NavOverride which, string target) =>
        m_navOverrides[(int)which] = target;
}
