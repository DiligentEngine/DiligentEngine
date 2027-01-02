namespace Diligent.GUI;

using System;
using System.Collections.Generic;
using Diligent.Core;

// The one button core. It activates on a click, Return, Space or the pad's South; `toggle` makes
// it hold a checked state; `action-on="press"` activates it on the press instead of the release;
// `repeat` activates it again while it is held; a group makes its toggles exclusive.
//
// ONE WIDGET WITH FLAGS, NOT A WIDGET PER KIND. An icon button has an icon, a toggle button
// `toggle`, a repeat button `repeat`, and CheckBox, Radio and ToggleSwitch are this core with an
// indicator part. A sheet's `button { ... }` therefore reaches all of them, which separate classes
// would not.
//
// A BUTTON IS A CONTAINER. `text` and `icon` are shorthands for PARTS it makes, a Label and an
// Image that are nodes of their own and take the button's text style, and markup may put anything
// else inside it. That is why the parts are tagged `text` and `icon` rather than `label`: a
// sheet's labels are not a button's text.
//
// A CHANGE THE USER MAKES REPORTS `change`; A STATE SET FROM CODE REPORTS NOTHING but to bindings,
// as a range's value does. ApplyChecked is the quiet path and ChangeCheckedByUser is the loud one,
// and every entry point picks one deliberately.
//
// KEEPSCHECKED IS WHAT MAKES A RADIO A RADIO. A click on an already checked button normally
// unchecks it; one that keeps its check does not, and that is decided by its group allowing none,
// by SetKeepsChecked, or simply by having a group `name`. A named button is therefore exclusive
// without any group object existing.
//
// A GROUP IS EITHER AN OBJECT OR A NAME, and the name's scope is the GUI the button is in, so two
// windows' groups of one name never meet. CollectGroup answers both: a group object lists its
// members in join order, a name is walked for in tree order.
//
// THE ARROWS MOVE ROUND AN EXCLUSIVE GROUP, CHECKING AS THEY GO, as a browser's radios do. Down
// and the arrow toward the inline end go on, Up and toward the start go back, and the walk skips
// what cannot take it rather than stopping there.
//
// A `repeat` BUTTON PAUSES WHILE THE POINTER IS OFF IT and resumes when it comes back, which is
// why the tick returns true without counting rather than ending. Its clock starts at minus the
// delay, so the delay and the interval are one counter.
//
// AN INDETERMINATE BUTTON SETTLES ON THE FIRST CHOICE, and a choice from indeterminate goes to
// CHECKED rather than toggling, which is what a tri-state check box does.

/// An exclusive group of toggle buttons from code; markup groups them by a `name`. At most one is
/// checked, and unless it allows none, a click on the checked one leaves it checked.
public partial class ButtonGroup
{
    /// Not owned: each button leaves as it goes.
    private readonly List<ButtonBase> m_buttons = [];

    private System.Action<ButtonBase>? m_onChanged;

    /// A click on the checked button unchecks it.
    public bool AllowsNone { get; set; }

    /// The buttons in it, in the order they joined.
    public IReadOnlyList<ButtonBase> Buttons => m_buttons;

    /// The checked one, if any.
    public ButtonBase? Checked
    {
        get
        {
            foreach (ButtonBase b in m_buttons)
            {
                if (b.Checked)
                {
                    return b;
                }
            }

            return null;
        }
    }

    /// The user checked `button`; not code's changes.
    public void SetOnChanged(System.Action<ButtonBase>? callback) => m_onChanged = callback;

    internal void Join(ButtonBase button) => m_buttons.Add(button);

    internal void Leave(ButtonBase button) => m_buttons.Remove(button);

    internal void NotifyChanged(ButtonBase button) => m_onChanged?.Invoke(button);
}

/// A button's indicator: a node of its own, laid out among the button's children and sized by a
/// sheet, drawn by its button from the button's parts.
[GuiReflect]
public partial class ButtonIndicator : UIWidget
{
    /// Its parent, which owns it.
    private readonly ButtonBase m_owner;

    public ButtonIndicator(ButtonBase owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        m_owner = owner;
        Tag = "indicator";

        // A press on it is the button's.
        HitTestVisible = false;
    }

    public override Float2 MeasureContent(Float2 available) => m_owner.IndicatorSizeInternal;

    public override void OnDraw(DrawContext ctx, Rect localBounds) =>
        m_owner.DrawIndicatorInternal(ctx, ContentBounds);
}

[GuiReflect]
public partial class ButtonBase : UIWidget
{
    private readonly Observable m_checkedChanged = new Observable();
    private readonly Observable m_textChanged = new Observable();

    private System.Action? m_onClick;
    private System.Action<bool>? m_onToggled;
    private ButtonGroup? m_group;
    private string m_name = string.Empty;
    private Label? m_textPart;

    /// Its access key, from the ampersand mark in its text.
    private uint m_mnemonic;

    private Image? m_iconPart;
    private string m_iconSource = string.Empty;

    /// Shown while checked.
    private string m_checkedIconSource = string.Empty;

    private ButtonIndicator? m_indicator;
    private ButtonAction m_actionOn = ButtonAction.Release;
    private bool m_toggle;
    private bool m_checked;
    private bool m_indeterminate;
    private bool m_keepsChecked;

    /// Its text is its command's label.
    private bool m_textFromCommand;

    private bool m_repeat;

    /// Held, repeating.
    private bool m_repeating;

    /// Its tick is running.
    private bool m_repeatRunning;

    private float m_repeatDelay = 0.5f;
    private float m_repeatInterval = 0.08f;

    /// Seconds toward the next repeat; below 0 it is still in the delay.
    private float m_repeatClock;

    protected ButtonBase()
    {
        // What a screen reader takes it for.
        AccessRoleName = "button";

        TabFocusable = true;

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            SetTextAlignment(TextHAlign.Center, TextVAlign.Middle);
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.ColumnGap = 6.0f;
            });
        }
    }

    /// A screen reader may press it.
    public override bool AccessActivates => true;

    public bool HasOnClick => m_onClick != null;

    public ButtonAction ActionOn
    {
        get => m_actionOn;
        set => m_actionOn = value;
    }

    /// "release" or "press", as markup and a sheet write it.
    [GuiProperty("action-on")]
    public string ActionOnName
    {
        get => (m_actionOn == ButtonAction.Press) ? "press" : "release";
        set => m_actionOn = string.Equals(value, "press", StringComparison.Ordinal)
            ? ButtonAction.Press
            : ButtonAction.Release;
    }

    /// Activates again while held: on the press, then after the delay at the interval.
    [GuiProperty("repeat")]
    public bool Repeat
    {
        get => m_repeat;
        set => m_repeat = value;
    }

    [GuiProperty("repeat-delay")]
    public float RepeatDelay
    {
        get => m_repeatDelay;
        set => m_repeatDelay = Diligent.Core.Math.Max(0.0f, value);
    }

    [GuiProperty("repeat-interval")]
    public float RepeatInterval
    {
        get => m_repeatInterval;
        set => m_repeatInterval = Diligent.Core.Math.Max(0.01f, value);
    }

    /// Whether it holds a checked state: a click checks and unchecks it.
    [GuiProperty("toggle")]
    public bool IsToggle
    {
        get => m_toggle;
        set
        {
            if (value == m_toggle)
            {
                return;
            }

            m_toggle = value;
            if (!m_toggle)
            {
                ApplyChecked(false);
            }
        }
    }

    /// Its access key: the character its text marked with an ampersand.
    public override uint Mnemonic => m_mnemonic;

    /// A checked button that keeps its check, as a radio does, is its focus group's current member.
    public override bool IsCurrentInGroup => m_checked && KeepsChecked;

    /// Whether it is checked, a read a binding records. Set from code, an exclusive group's others
    /// clear and no events are sent.
    [GuiProperty("checked", GuiPropertyFlags.TwoWay)]
    public bool Checked
    {
        get
        {
            m_checkedChanged.Track();
            return m_checked;
        }

        set
        {
            if (m_toggle || !value)
            {
                ApplyChecked(value);
            }
        }
    }

    /// The group it is in; null means none, and a group's toggles are exclusive.
    public ButtonGroup? Group
    {
        get => m_group;
        set
        {
            if (value == m_group)
            {
                return;
            }

            m_group?.Leave(this);
            m_group = value;
            m_group?.Join(this);
        }
    }

    /// Its group's name in markup: buttons of one name in one GUI are a group.
    [GuiProperty("name")]
    public string Name
    {
        get => m_name;
        set => m_name = value;
    }

    /// Its text, a part it makes after its icon; empty means none.
    [GuiProperty("", GuiPropertyFlags.Translatable, "name")]
    public string Text
    {
        get
        {
            m_textChanged.Track();
            return (m_textPart != null) ? m_textPart.Text : string.Empty;
        }

        set
        {
            m_textFromCommand = false;
            ApplyText(value);
        }
    }

    /// Its icon by path, loaded through the GUI's resource provider; empty means none.
    [GuiProperty("icon")]
    public string Icon
    {
        get => m_iconSource;
        set
        {
            m_iconSource = value;
            ShowIconSource();
        }
    }

    /// A toggle's icon while it is checked, as a play button shows pause while it plays; empty
    /// means its icon either way.
    [GuiProperty("checked-icon")]
    public string CheckedIcon
    {
        get => m_checkedIconSource;
        set
        {
            m_checkedIconSource = value;
            ShowIconSource();
        }
    }

    /// The parts it made; null until it has them.
    public Label? TextPart => m_textPart;

    public Image? IconPart => m_iconPart;

    public Node? IndicatorPart => m_indicator;

    public override uint WidgetStateFlags =>
        (m_checked ? WidgetStates.Checked : WidgetStates.None)
        | (m_indeterminate ? WidgetStates.Indeterminate : WidgetStates.None);

    /// The indicator's size when nothing sizes it; the indicator reads it through this.
    internal Float2 IndicatorSizeInternal => IndicatorSize;

    private bool KeepsChecked
    {
        get
        {
            if (m_group != null)
            {
                return !m_group.AllowsNone;
            }

            // A named button is exclusive with no group object. See the file comment.
            return m_keepsChecked || (m_name.Length != 0);
        }
    }

    /// Where its first part goes: after its indicator.
    private int PartIndex => (m_indicator != null) ? 1 : 0;

    /// Invoked on each activation: a click, a key, a repeat.
    public void SetOnClick(System.Action? callback) => m_onClick = callback;

    /// Toggled by the user, on each change the user makes and not code's.
    public void SetOnToggled(System.Action<bool>? callback) => m_onToggled = callback;

    /// The buttons of its group, itself among them, in tree order for a name's; none when
    /// ungrouped.
    public void CollectGroup(List<ButtonBase> outGroup)
    {
        ArgumentNullException.ThrowIfNull(outGroup);

        if (m_group != null)
        {
            outGroup.AddRange(m_group.Buttons);
            return;
        }

        if (m_name.Length == 0)
        {
            return;
        }

        Node? root = RootNode;
        if (root != null)
        {
            CollectNamed(root, outGroup);
        }
    }

    /// Its icon as a drawable; null takes the part away.
    public void SetIcon(Drawable? icon)
    {
        if (icon == null)
        {
            m_iconPart?.RemoveFromParent();
            m_iconPart = null;
            return;
        }

        EnsureIconPart();
        m_iconPart!.SetDrawable(icon);
    }

    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (name.Equals("text", StringComparison.Ordinal))
        {
            Text = value.ToString();
            return true;
        }

        return base.SetMarkupAttribute(name, value);
    }

    /// Its text's first baseline, so a row aligned by baseline lines buttons up with labels: the
    /// text part sits centred across its content box.
    public override float BaselineAt(Float2 size)
    {
        if ((m_textPart == null) || !m_textPart.Displayed)
        {
            return base.BaselineAt(size);
        }

        Thickness c = Chrome;
        Thickness pc = m_textPart.Chrome;

        // Its arranged height, or one line's before it is arranged.
        float partH = (m_textPart.Size.Y > 0.0f)
            ? m_textPart.Size.Y
            : m_textPart.GetTextLayout().LineHeight + pc.TotalVertical;

        float contentH = Diligent.Core.Math.Max(0.0f, size.Y - c.TotalVertical);
        return c.Top + ((contentH - partH) * 0.5f)
            + m_textPart.BaselineAt(new Float2(m_textPart.Size.X, partH));
    }

    /// A button with no text of its own shows its command's label.
    public override void OnBoundCommandText(ReadOnlySpan<char> label, ReadOnlySpan<char> icon,
        ReadOnlySpan<char> shortcut)
    {
        if ((Text.Length != 0) && !m_textFromCommand)
        {
            return;
        }

        ApplyText(label);
        m_textFromCommand = true;
    }

    public override void OnBoundCommandState(BoundCommandState state)
    {
        Enabled = state.Available;
        if (m_toggle)
        {
            ApplyChecked(state.Checked);
        }
    }

    /// Draws the indicator into `area`, its content box in its own space; the indicator reads it
    /// through this.
    internal void DrawIndicatorInternal(DrawContext ctx, Rect area) => DrawIndicator(ctx, area);

    /// The indicator's size when nothing sizes it.
    protected virtual Float2 IndicatorSize => new Float2(20.0f, 20.0f);

    /// Makes the indicator part, first among its children; the button draws it.
    protected void MakeIndicator()
    {
        if (m_indicator != null)
        {
            return;
        }

        m_indicator = new ButtonIndicator(this);
        AddChildAt(m_indicator, 0);
    }

    protected virtual void DrawIndicator(DrawContext ctx, Rect area)
    {
    }

    /// A radio's way: a click on it checked leaves it checked, grouped or not.
    protected void SetKeepsChecked(bool keeps) => m_keepsChecked = keeps;

    /// The mixed state: a check box shows it until it is set.
    protected bool IndeterminateState
    {
        get => m_indeterminate;
        set
        {
            if (value == m_indeterminate)
            {
                return;
            }

            m_indeterminate = value;
            MarkStyleStateDirty(StateIndeterminate);
            RedrawIndicator();
        }
    }

    /// The checked state changed; a switch moves its knob.
    protected virtual void OnCheckedChange()
    {
    }

    /// One activation: a toggle toggles unless an exclusive group keeps it, a command runs, and the
    /// click callback is invoked.
    protected void Activate()
    {
        if (m_toggle && !HasCommand)
        {
            bool keep = m_checked && !m_indeterminate && KeepsChecked;
            if (!keep)
            {
                // From indeterminate the choice is CHECKED. See the file comment.
                ChangeCheckedByUser(m_indeterminate || !m_checked);
            }
        }

        if (HasCommand)
        {
            // Bound to a command, the command decides, and its state comes back.
            RunBoundCommand();
        }

        m_onClick?.Invoke();
    }

    /// Return, Space and the pad's South all arrive as a click.
    protected override bool OnActivate() => ActivateAsClick();

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // A click inside a clickable card is the button's, not the card's.
        e.Handled = true;
        Activate();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Button != MouseButton.Left)
            || ((m_actionOn != ButtonAction.Press) && !m_repeat))
        {
            return;
        }

        e.Handled = true;

        // It activates now, so the release must make no second click.
        EventDispatcher?.SuppressClick();
        ActivateAsClick();

        if (m_repeat)
        {
            StartRepeat();
        }
    }

    protected override void OnMouseUp(MouseEvent e) => m_repeating = false;

    protected override void OnPointerCancel(MouseEvent e) => m_repeating = false;

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Modifiers != 0) || !m_toggle)
        {
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;

        // Down and the arrow toward the inline end go on; Up and toward the start go back.
        int step = (key == KeyCode.Down) ? 1 : (key == KeyCode.Up) ? -1 : InlineStep(key);
        if (step == 0)
        {
            return;
        }

        List<ButtonBase> group = [];
        CollectGroup(group);
        if (group.Count < 2)
        {
            return;
        }

        int at = 0;
        while ((at < group.Count) && !ReferenceEquals(group[at], this))
        {
            at++;
        }

        if (at == group.Count)
        {
            return;
        }

        // The next one that can take it, round the group, skipping what cannot.
        for (int n = 1; n < group.Count; n++)
        {
            ButtonBase next = group[(step > 0)
                ? (at + n) % group.Count
                : (at + group.Count - n) % group.Count];

            if (!next.IsTreeEnabled || !next.Displayed || !next.TabFocusable)
            {
                continue;
            }

            next.RequestFocus();
            if (!next.m_checked)
            {
                next.ActivateAsClick();
            }

            break;
        }

        e.Handled = true;
    }

    /// Its text part takes its font, colour and alignment; a sheet's inheritance gives the same.
    protected override void OnTextStyleChange()
    {
        if (m_textPart == null)
        {
            return;
        }

        ShareTextStyle(m_textPart);
        using (new Node.StyleWriteScope(m_textPart))
        {
            m_textPart.SetTextAlignment(TextAlignH, TextVAlign.Middle);
        }
    }

    private void ApplyText(ReadOnlySpan<char> marked)
    {
        // Its access key: `&File` shows `File`, F its key.
        Mnemonic mnemonic = new Mnemonic();
        Mnemonics.Parse(marked, mnemonic);
        m_mnemonic = mnemonic.Key;

        string text = mnemonic.Shown;
        if ((text.Length == 0) && (m_textPart == null))
        {
            return;
        }

        if (m_textPart == null)
        {
            m_textPart = new Label
            {
                // NOT A `label`: a sheet's labels are not a button's text.
                Tag = "text",
                HitTestVisible = false,
            };

            using (new Node.StyleWriteScope(m_textPart))
            {
                // Its button's alignment.
                m_textPart.SetTextAlignment(TextAlignH, TextVAlign.Middle);

                // It takes the space the icon and the indicator leave, its text aligned in it, and
                // may be narrower than its text: then the text overflows from where its own
                // alignment puts it, as a CSS button's text does, rather than the button centring a
                // part wider than the room and spilling it past the start padding.
                m_textPart.EditLayoutStyle(s =>
                {
                    s.Grow = 1.0f;
                    s.MinWidth = LayoutLength.Px(0.0f);
                });
            }

            ShareTextStyle(m_textPart);
            AddChildAt(m_textPart, PartIndex + ((m_iconPart != null) ? 1 : 0));
        }

        m_textPart.SetMnemonicRange(mnemonic.Start, mnemonic.End);
        if (string.Equals(text, m_textPart.Text, StringComparison.Ordinal))
        {
            return;
        }

        m_textPart.Text = text;
        m_textPart.SetMnemonicRange(mnemonic.Start, mnemonic.End);
        m_textChanged.Notify();
    }

    private void EnsureIconPart()
    {
        if (m_iconPart != null)
        {
            return;
        }

        m_iconPart = new Image
        {
            Tag = "icon",

            // A press on it is the button's.
            HitTestVisible = false,
            Fit = ObjectFit.Contain,
        };

        AddChildAt(m_iconPart, PartIndex);
    }

    /// The icon its state shows: the checked one while checked where it has one, else its own.
    private void ShowIconSource()
    {
        string path = (m_checked && (m_checkedIconSource.Length != 0))
            ? m_checkedIconSource
            : m_iconSource;

        if (path.Length == 0)
        {
            SetIcon(null);
            return;
        }

        EnsureIconPart();
        m_iconPart!.Source = path;
    }

    /// The quiet path: no events but to bindings. See the file comment.
    private void ApplyChecked(bool check)
    {
        bool settled = m_indeterminate;
        if ((check == m_checked) && !settled)
        {
            return;
        }

        // A choice settles the mixed state.
        m_indeterminate = false;

        bool changed = check != m_checked;
        m_checked = check;
        MarkStyleStateDirty(StateChecked | StateIndeterminate);
        RedrawIndicator();

        if (changed)
        {
            if (m_checkedIconSource.Length != 0)
            {
                // Its checked icon, or its own again.
                ShowIconSource();
            }

            m_checkedChanged.Notify();
            OnCheckedChange();
        }

        // An exclusive group's others clear.
        if (m_checked)
        {
            List<ButtonBase> group = [];
            CollectGroup(group);
            foreach (ButtonBase other in group)
            {
                if (!ReferenceEquals(other, this) && other.m_toggle)
                {
                    other.ApplyChecked(false);
                }
            }
        }
    }

    /// The loud path: the toggled callback, the group, and a `change` event.
    private void ChangeCheckedByUser(bool check)
    {
        bool before = m_checked;
        ApplyChecked(check);
        if (m_checked == before)
        {
            return;
        }

        m_onToggled?.Invoke(m_checked);
        if (m_checked && (m_group != null))
        {
            m_group.NotifyChanged(this);
        }

        SendEvent(new Event(EventType.Changed, this));
    }

    private void RedrawIndicator()
    {
        Invalidate();
        m_indicator?.Invalidate();
    }

    private void CollectNamed(Node node, List<ButtonBase> outGroup)
    {
        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            if ((child is ButtonBase b) && (b.m_group == null)
                && string.Equals(b.m_name, m_name, StringComparison.Ordinal))
            {
                outGroup.Add(b);
            }

            CollectNamed(child, outGroup);
        }
    }

    /// Held, it activates again after the delay, then at the interval, while the pointer is over
    /// it. See the file comment on the pause.
    private void StartRepeat()
    {
        m_repeating = true;
        m_repeatClock = -m_repeatDelay;
        if (m_repeatRunning || (ActionManager == null))
        {
            return;
        }

        m_repeatRunning = true;
        RunAction(new TickAction(elapsed =>
        {
            if (!m_repeating || !IsTreeEnabled)
            {
                m_repeating = false;
                m_repeatRunning = false;
                return false;
            }

            if (!Hovered)
            {
                // Paused while the pointer is off it, not ended.
                return true;
            }

            m_repeatClock += (float)elapsed.TotalSeconds;
            while (m_repeating && (m_repeatClock >= m_repeatInterval))
            {
                m_repeatClock -= m_repeatInterval;
                ActivateAsClick();
            }

            return true;
        }));
    }
}
