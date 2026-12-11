namespace Diligent.GUI;

// A node's state bits, which are what a sheet's pseudo-classes match on, and the values that
// decide whether it is seen, laid out, enabled and hit: visible, displayed, enabled, alpha and
// hit-test visible, with the pointer states the dispatcher sets as its paths move.
//
// THE BIT NUMBERS HAVE GAPS AND THE GAPS ARE DELIBERATE. Bits 12 to 17 belong to the selector's
// own flags and bit 21 to :root, so Selected starts at 18 and Leaving at 22. The Beef recorded
// that in two short comments, which are kept: a reader renumbering these to close the gaps would
// make every compiled sheet match the wrong thing.

public partial class Node
{
    public const uint StateHover = 1u << 0;
    public const uint StateFocus = 1u << 1;
    public const uint StateActive = 1u << 2;
    public const uint StateDisabled = 1u << 3;
    public const uint StateFocusVisible = 1u << 4;
    public const uint StateEnabled = 1u << 5;
    public const uint StateFocusWithin = 1u << 6;
    public const uint StateChecked = 1u << 7;
    public const uint StateIndeterminate = 1u << 8;
    public const uint StateReadOnly = 1u << 9;
    public const uint StateReadWrite = 1u << 10;
    public const uint StatePlaceholderShown = 1u << 11;

    /// After the selector's own flags, which are bits 12 to 17.
    public const uint StateSelected = 1u << 18;

    public const uint StateDropTarget = 1u << 19;
    public const uint StateDragSource = 1u << 20;

    /// After :root, which is bit 21.
    public const uint StateLeaving = 1u << 22;

    public const uint StateEntering = 1u << 23;

    private float m_alpha = 1.0f;
    private bool m_visible = true;
    private bool m_enabled = true;
    private bool m_clipChildren;
    private bool m_hovered;
    private bool m_pressed;
    private bool m_hitTestVisible = true;

    /// What Displayed = true gives back.
    private Display m_displayBeforeNone = Display.Flex;

    /// Leave was called; it goes once its exit ends.
    private bool m_leaving;

    /// Its removal waits in the mutation queue.
    private bool m_leaveQueued;

    /// 1 in :entering, 2 moving to its own style, 0 arrived.
    private byte m_enterPhase;

    /// Hidden, as CSS `visibility: hidden`: not drawn and takes no input, but keeps its place in
    /// the layout. Displayed = false takes it out instead.
    [GuiProperty]
    public bool Visible
    {
        get => m_visible;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotVisibility));
            if (value == m_visible)
            {
                return;
            }

            m_visible = value;
            HandleVisibilityChange();
        }
    }

    /// Shown, and every ancestor shown and displayed too.
    public bool IsTreeVisible =>
        m_visible && Displayed && ((Parent == null) || Parent.IsTreeVisible);

    /// In the layout, or out of it with its subtree, as CSS `display: none`: a page switched away,
    /// a panel collapsed. Shown again, it takes back the display kind it had.
    [GuiProperty]
    public bool Displayed
    {
        get => m_layoutStyle.Kind != Display.None;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotDisplay));
            if (value == Displayed)
            {
                return;
            }

            if (value)
            {
                m_layoutStyle.Kind = m_displayBeforeNone;
            }
            else
            {
                m_displayBeforeNone = m_layoutStyle.Kind;
                m_layoutStyle.Kind = Display.None;
            }

            RequestBoxLayout();
            Invalidate();
        }
    }

    [GuiProperty]
    public bool Enabled
    {
        get => m_enabled;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotEnabled));
            if (value == m_enabled)
            {
                return;
            }

            m_enabled = value;
            HandleEnabledChange();
        }
    }

    /// Enabled itself and under enabled ancestors: a disabled panel disables what it holds.
    public bool IsTreeEnabled => m_enabled && ((Parent == null) || Parent.IsTreeEnabled);

    /// NO EQUALITY CHECK, unlike the four above it, and that is the Beef's: setting Alpha to what
    /// it already is still pins the slot and still invalidates. Left exactly as written, since a
    /// sheet handing a node back its own opacity is how a pin is meant to be taken.
    public float Alpha
    {
        get => m_alpha;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotOpacity));
            m_alpha = value;
            Invalidate();
        }
    }

    /// Alpha, as markup and bindings name it.
    [GuiProperty]
    public float Opacity
    {
        get => m_alpha;
        set => Alpha = value;
    }

    /// When false, this node is transparent to the pointer: a hit test skips it, so clicks fall
    /// through to whatever is behind, though it still draws. Its children are still hit tested.
    public bool HitTestVisible
    {
        get => m_hitTestVisible;
        set => m_hitTestVisible = value;
    }

    /// Under the pointer, this node or one inside it, which is `:hover`. Set by the dispatcher as
    /// its hover path changes.
    public bool Hovered
    {
        get => m_hovered;
        set
        {
            if (value == m_hovered)
            {
                return;
            }

            m_hovered = value;
            OnPointerStateChange();
        }
    }

    /// Pressed: a press on this node, or inside it, not yet released, which is `:active`. Set by
    /// the dispatcher as its press path changes.
    public bool Pressed
    {
        get => m_pressed;
        set
        {
            if (value == m_pressed)
            {
                return;
            }

            m_pressed = value;
            OnPointerStateChange();
        }
    }

    protected void HandleVisibilityChange()
    {
        OnVisibilityChange();
        Invalidate();
        if (!m_visible)
        {
            // Hidden, it marks itself alone: what drew it must draw again.
            MarkAncestorsForRedraw();
        }

        // Hidden keeps its place, so no layout.
        SendEvent(new Event(EventType.VisibilityChanged, this));
    }

    protected void HandleEnabledChange()
    {
        OnEnabledChange();
        MarkStyleStateDirty(StateDisabled | StateEnabled);
        Invalidate();
        SendEvent(new Event(EventType.EnabledChanged, this));
    }

    protected virtual void OnPointerStateChange()
    {
        MarkStyleStateDirty(StateHover | StateActive);
        Invalidate();
    }
}
