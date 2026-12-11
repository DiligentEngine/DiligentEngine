using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// Window: a movable panel with a title bar and a content area. Modeled on eepp's UIWindow (role
// only). Dragging the title bar moves the window (or, handed over, starts a drag source's drag);
// with `resizable`, dragging the bottom-right grip resizes it (clamped to a minimum); either
// reported once the press lets go; with `closable`, a close button in the title bar closes it.
// Pressing anywhere on the title raises the window to the front. It arranges its parts itself
// (title bar, content, grip), its look the theme's (window::title, ::grip, `window titlebar >
// close`). Movement uses incremental world-space cursor deltas via an internal DragHandle that
// follows the Slider and ScrollBar capture discipline (its own dragging flag, so a drag that
// leaves the handle keeps tracking). Nested parent transforms are not accounted for (deltas are
// treated as parent-local), which is fine for top-level windows under an untransformed root.

/// A widget that reports incremental world-space cursor deltas while dragged. Internal to Window
/// (title bar and resize grip), but generally reusable.
public partial class DragHandle : UIWidget
{
    private System.Action<Float2>? m_onDrag;
    private System.Action? m_onPressed;
    private System.Action? m_onReleased;
    private bool m_dragging;
    private bool m_moved;
    private bool m_dragsItself = true;
    private Float2 m_last = new Float2(0.0f, 0.0f);

    /// Whether its press drags it (the default); off, its press is a drag source's (its own,
    /// SetDragSource, or an ancestor's): what a floating dock window's title bar does.
    public bool DragsItself
    {
        get => m_dragsItself;
        set => m_dragsItself = value;
    }

    /// Each incremental cursor delta.
    public void SetOnDrag(System.Action<Float2>? callback) => m_onDrag = callback;

    /// A press of any button on it.
    public void SetOnPressed(System.Action? callback) => m_onPressed = callback;

    /// The press that dragged it let go (after OnDrag moved something).
    public void SetOnReleased(System.Action? callback) => m_onReleased = callback;

    // A press moves or resizes the window: a drag from what holds it is not offered.
    public override bool OwnsPressDrag(Float2 local) => m_dragsItself;

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;

        // Raise on any button.
        m_onPressed?.Invoke();

        // But only the left button drags.
        if ((e.Button != MouseButton.Left) || !m_dragsItself)
        {
            return;
        }

        m_dragging = true;
        m_moved = false;
        m_last = e.Position;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        Float2 delta = new Float2(e.Position.X - m_last.X, e.Position.Y - m_last.Y);
        m_last = e.Position;
        m_moved = m_moved || (delta.X != 0.0f) || (delta.Y != 0.0f);
        m_onDrag?.Invoke(delta);
    }

    protected override void OnMouseUp(MouseEvent e) => LetGo();

    protected override void OnPointerCancel(MouseEvent e) => LetGo();

    private void LetGo()
    {
        bool moved = m_dragging && m_moved;
        m_dragging = false;
        m_moved = false;
        if (moved)
        {
            m_onReleased?.Invoke();
        }
    }
}

/// A window's close button (`window titlebar > close`): a cross in its text colour.
public partial class WindowCloseButton : ButtonBase
{
    public WindowCloseButton()
    {
        Tag = "close";

        // Escape closes from the keys.
        TabFocusable = false;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(10.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect area = ContentBounds;
        float r = Diligent.Core.Math.Min(area.Width, area.Height) * 0.5f;
        float cx = area.X + (area.Width * 0.5f);
        float cy = area.Y + (area.Height * 0.5f);
        PathBuilder cross = new PathBuilder();
        cross.MoveTo(cx - r, cy - r);
        cross.LineTo(cx + r, cy + r);
        cross.MoveTo(cx + r, cy - r);
        cross.LineTo(cx - r, cy + r);
        ctx.VG.StrokePath(cross.ToPath(), TextColor,
            new StrokeStyle(1.5f, VGLineCap.Round, VGLineJoin.Round));
    }

    // Its press is its own: the title bar under it does not start a move.
    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button == MouseButton.Left)
        {
            e.Handled = true;
        }
    }
}

/// A window's resize grip: diagonal lines in the corner, in window::grip's colour.
public partial class WindowGrip : DragHandle
{
    private Color m_color = new Color(0.55f, 0.59f, 0.66f, 1.0f);

    public WindowGrip()
    {
        Tag = "grip";
    }

    public Color LineColor
    {
        get => m_color;
        set
        {
            m_color = value;
            Invalidate();
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);

        // Its lines in the corner it sits in: bottom right, bottom left in right to left.
        Rect b = LocalBounds;
        bool rtl = IsRightToLeft;
        PathBuilder lines = new PathBuilder();
        for (float k = 4.0f; k <= 12.0f; k += 4.0f)
        {
            lines.MoveTo(Rect.MirroredX((b.X + b.Width) - 3.0f, b, rtl),
                (b.Y + b.Height) - 3.0f - k);

            lines.LineTo(Rect.MirroredX((b.X + b.Width) - 3.0f - k, b, rtl),
                (b.Y + b.Height) - 3.0f);
        }

        ctx.VG.StrokePath(lines.ToPath(), m_color,
            new StrokeStyle(1.2f, VGLineCap.Round, VGLineJoin.Round));
    }
}

[GuiReflect(true)]
public partial class Window : UIWidget
{
    private readonly DragHandle m_titleBar;
    private readonly Label m_title;
    private readonly WindowCloseButton m_closeButton;
    private readonly UIWidget m_contentHost;
    private readonly WindowGrip m_resizeGrip;

    private bool m_closable = true;
    private bool m_resizable = true;
    private System.Action? m_onClose;
    private System.Action? m_onUserArranged;
    private bool m_open;
    private bool m_modal;

    // Its `back` handler while open modal.
    private uint m_backHandler;

    private Float2 m_minSize = new Float2(120.0f, 60.0f);

    /// The height follows the content (FitsHeightToContent).
    private bool m_fitsHeight;

    private float m_titleBarHeight = 28.0f;
    private readonly float m_gripSize = 14.0f;
    private Color m_bodyColor = new Color(0.16f, 0.17f, 0.21f, 1.0f);
    private Color m_titleColor = new Color(0.24f, 0.28f, 0.36f, 1.0f);
    private Color m_gripColor = new Color(0.40f, 0.44f, 0.52f, 1.0f);

    public Window()
    {
        Tag = "window";

        // What a screen reader takes it for.
        AccessRoleName = "window";

        ClipChildren = true;

        // Its own box, which a sheet's (rounded, bordered, shadowed) replaces.
        SetBox(NodeBox.FilledBox(m_bodyColor, new NodeBox()));

        m_titleBar = new DragHandle
        {
            Tag = "titlebar",
        };

        using (new StyleWriteScope(m_titleBar))
        {
            m_titleBar.EditLayoutStyle(st =>
            {
                st.Direction = FlexDirection.Row;
                st.AlignItems = Align.Center;
                st.ColumnGap = 6.0f;
            });

            // The same at both ends: right to left, the bar is the mirror of left to right.
            m_titleBar.Padding = new Thickness(8.0f, 0.0f, 8.0f, 0.0f);
        }

        m_titleBar.SetOnDrag(delta =>
            Position = new Float2(Position.X + delta.X, Position.Y + delta.Y));

        m_titleBar.SetOnPressed(ToFront);
        m_titleBar.SetOnReleased(UserArranged);
        AddChild(m_titleBar);

        m_title = new Label();

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(m_title))
        {
            m_title.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);

            // Clicks fall through to the draggable title bar.
            m_title.HitTestVisible = false;
            m_title.EditLayoutStyle(st => st.Grow = 1.0f);
        }

        m_titleBar.AddChild(m_title);
        m_closeButton = new WindowCloseButton();
        m_closeButton.SetOnClick(RequestClose);
        m_titleBar.AddChild(m_closeButton);

        m_contentHost = new UIWidget
        {
            ClipChildren = true,
        };

        AddChild(m_contentHost);

        m_resizeGrip = new WindowGrip();
        m_resizeGrip.SetOnDrag(ResizeBy);
        m_resizeGrip.SetOnPressed(ToFront);
        m_resizeGrip.SetOnReleased(UserArranged);
        m_resizeGrip.Cursor = Cursor.NwseResize;
        AddChild(m_resizeGrip);
        RefreshPartNodes();
    }

    /// The area for window content (add your widgets here).
    public Node Content => m_contentHost;

    // Markup's children are its content.
    public override Node ChildHost => m_contentHost;

    [GuiProperty("title", GuiPropertyFlags.None, "name")]
    public string Title
    {
        get => m_title.Text;
        set => m_title.Text = value;
    }

    /// Whether its height follows its content: at each layout the height becomes what the content
    /// asks for at the window's width, under the title bar, the window's middle kept where it was.
    /// For a dialog whose content changes while it is open (a stage shown, a line that wraps); the
    /// resize grip then changes only the width.
    public bool FitsHeightToContent
    {
        get => m_fitsHeight;
        set
        {
            m_fitsHeight = value;
            RequestLayout();
        }
    }

    /// Its close button shows (a click on it, like Escape on a dialog, closes it).
    [GuiProperty("closable")]
    public bool Closable
    {
        get => m_closable;
        set
        {
            m_closable = value;
            m_closeButton.Displayed = value;
        }
    }

    /// Its grip shows and resizes it.
    [GuiProperty("resizable")]
    public bool Resizable
    {
        get => m_resizable;
        set
        {
            m_resizable = value;
            m_resizeGrip.Displayed = value;
        }
    }

    /// Whether `back` (Escape, the pad's East) asks it to close while it is open modal: when it
    /// may be closed.
    public virtual bool AnswersBack => m_closable;

    public float TitleBarHeight
    {
        get => m_titleBarHeight;
        set
        {
            m_titleBarHeight = Diligent.Core.Math.Max(1.0f, value);
            Relayout();
        }
    }

    /// Its title bar (what dragging it moves the window; DragHandle.DragsItself hands the press to
    /// a drag source instead).
    public DragHandle TitleBar => m_titleBar;

    public bool IsOpen => m_open;

    public bool IsModal => m_modal;

    public void SetMinSize(Float2 size) => m_minSize = size;

    /// Asked to close (its close button, or `back` while it is open modal): a window closes; a
    /// dialog answers as its cancel does.
    public virtual void RequestClose() => Close();

    public void SetBodyColor(Color color)
    {
        m_bodyColor = color;
        if (!IsBoxFromStyle)
        {
            SetBox(NodeBox.FilledBox(color, new NodeBox()));
        }
    }

    public void SetTitleColor(Color color)
    {
        m_titleColor = color;
        RefreshPartNodes();
    }

    /// Called when the window is closed via Close().
    public void SetOnClose(System.Action? callback) => m_onClose = callback;

    /// The user moved it by its title bar or resized it by its grip: called once the press lets
    /// go (not each move), with its place and size as they are then.
    public void SetOnUserArranged(System.Action? callback) => m_onUserArranged = callback;

    /// Shows it centred in `owner` as a MODAL window: a manual, modal popup of `owner`, so
    /// everything below it is inert (pointer, keys, bindings) until Close(), its `::backdrop`
    /// part dims the root behind it, Tab stays within, focus moves to its first focusable child
    /// and comes back when it closes. Popups opened inside it (a combo box's list) stack above it.
    public void OpenModal(Node owner) => OpenInternal(owner, true);

    /// Shows it centred in `root` as a normal (non-blocking) top-level window.
    public void Open(Node root) => OpenInternal(root, false);

    /// Removes the window (a modal one through the popup stack, which gives focus back), and calls
    /// the close callback. A window placed in a tree as a child, never opened, closes the same
    /// way: its close button works however it came to be shown.
    public new void Close()
    {
        if (!m_open && (Parent == null))
        {
            return;
        }

        EventDispatcher? dispatcher = EventDispatcher;
        if (m_modal && (dispatcher != null) && dispatcher.IsPopupOpen(this))
        {
            // Its OnClosed finishes.
            _ = dispatcher.ClosePopup(this);
            return;
        }

        RemoveFromParent();
        Closed();
        OnWindowGone();
    }

    /// Opens it where it is, over what holds it (a window a script added to a page); false in
    /// none.
    public bool OpenInPlace()
    {
        Node? parent = Parent;
        if (parent == null)
        {
            return false;
        }

        // One kept out of the layout until opened.
        Displayed = true;
        Open(parent);
        return true;
    }

    /// Opens it as a modal window over the GUI it is in; false in none.
    public bool OpenModalOver()
    {
        Node? root = RootNode;
        if ((root == null) || ReferenceEquals(root, this))
        {
            return false;
        }

        OpenModal(root);
        return true;
    }

    // Theming parts: window::title (header bar) / ::grip (resize handle).
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("title");
        outParts.Add("grip");
    }

    public override void OnSizeChange() => Relayout();

    // Its parts at their places: the title bar across the top, the content under it, the grip in
    // the corner. In the layout pass, where the content's sheet has applied, as MessageBox fits
    // its message.
    public override void OnLayout()
    {
        if (m_fitsHeight)
        {
            FitHeight();
        }

        Relayout();
    }

    // Its title bar and grip are nodes of their own: window::title and ::grip give them their
    // boxes, over their own colours.
    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        if (part.Equals("title", StringComparison.Ordinal)
            || part.Equals("grip", StringComparison.Ordinal))
        {
            RefreshPartNodes();
        }
    }

    /// It closed: IsOpen is false, though a modal one may still be playing its exit.
    protected virtual void OnWindowClosed()
    {
    }

    /// It was to open modal and its dispatcher refused it (SetModalInterceptor): it answers as
    /// closing it would, without having shown. A dialog answers as its cancel.
    protected virtual void OnModalRefused()
    {
        m_onClose?.Invoke();
        SendEvent(new Event(EventType.Close, this));
    }

    /// It has gone: out of the top layer, after its exit (a dialog written in a page goes back
    /// there now). Not when it opens again before its exit ends.
    protected virtual void OnWindowGone()
    {
    }

    // Its title takes its font (a sheet's inheritance gives the same).
    protected override void OnTextStyleChange() => ShareTextStyle(m_title, false);

    // The height the content asks for at this width, under the title bar, about the same middle.
    private void FitHeight()
    {
        Float2 size = Size;
        LayoutConstraints across = new LayoutConstraints(
            new Float2(size.X, 0.0f),
            new Float2(size.X, LayoutConstraints.Unbounded),
            new Float2(size.X, -1.0f),
            true,
            false);

        float height = m_titleBarHeight + m_contentHost.Measure(across).Y;
        if (MathF.Abs(height - size.Y) <= 0.5f)
        {
            return;
        }

        using (new StyleWriteScope(this))
        {
            Position = new Float2(Position.X, Position.Y + ((size.Y - height) * 0.5f));
            Size = new Float2(size.X, height);
        }
    }

    // The title bar's and the grip's boxes: their colours with window::title's and ::grip's over
    // them.
    private void RefreshPartNodes()
    {
        PartStyle title = GetPartStyle("title");
        PartStyle grip = GetPartStyle("grip");
        NodeBox own = NodeBox.FilledBox(m_titleColor, new NodeBox());
        title.Over(own);
        m_titleBar.SetBox(own, false);

        // Drawn as lines.
        m_resizeGrip.LineColor = grip.HasBackground ? grip.Box.BackgroundColor : m_gripColor;

        using (new StyleWriteScope(m_titleBar))
        {
            m_titleBar.Alpha = title.Opacity;
        }

        using (new StyleWriteScope(m_resizeGrip))
        {
            m_resizeGrip.Alpha = grip.Opacity;
        }
    }

    private void OpenInternal(Node owner, bool modal)
    {
        ArgumentNullException.ThrowIfNull(owner);

        // Not inside itself or what it holds: the tree would loop.
        for (Node? n = owner; n != null; n = n.Parent)
        {
            if (ReferenceEquals(n, this))
            {
                return;
            }
        }

        if (m_open)
        {
            return;
        }

        EventDispatcher? dispatcher = owner.EventDispatcher;
        if (modal && (dispatcher != null))
        {
            if (!dispatcher.AllowsModal(this))
            {
                // Never shown: answered as its cancel would answer.
                OnModalRefused();
                return;
            }

            m_modal = true;
            m_open = true;

            // In the root's space.
            CenterIn(owner.RootNode!);

            PopupOptions options = new PopupOptions
            {
                Kind = PopupKind.Manual,
                Modal = true,
                TakesFocus = true,
                OnClosed = reason => Closed(),

                // Closed, it plays the sheet's exit (a dialog fades out) before it goes.
                LeavesOnClose = true,
                OnGone = OnWindowGone,
            };

            // Back asks it to close, while it is open (under it is inert, so nothing else would
            // hear it).
            if (AnswersBack)
            {
                m_backHandler = OnCommand(Keys.BackCommand,
                    (ref CommandEvent command) => RequestClose());
            }

            dispatcher.OpenPopup(owner, this, options);
            return;
        }

        m_modal = false;
        owner.AddChild(this);
        CenterIn(owner);
        ToFront();
        m_open = true;
    }

    private void UserArranged() => m_onUserArranged?.Invoke();

    private void Closed()
    {
        m_open = false;
        m_modal = false;
        if (m_backHandler != 0)
        {
            _ = RemoveCommandHandler(m_backHandler);
        }

        m_backHandler = 0;
        OnWindowClosed();
        m_onClose?.Invoke();

        // A script's on("close").
        SendEvent(new Event(EventType.Close, this));
    }

    private void CenterIn(Node root)
    {
        Float2 r = root.Size;
        Float2 s = Size;
        Position = new Float2((r.X - s.X) * 0.5f, (r.Y - s.Y) * 0.5f);
    }

    // From its grip's corner: in right to left the grip is at its bottom left, so the left edge
    // follows the pointer and the right stays.
    private void ResizeBy(Float2 delta)
    {
        Float2 s = Size;
        bool rtl = IsRightToLeft;
        float width = Diligent.Core.Math.Max(m_minSize.X, s.X + (rtl ? -delta.X : delta.X));
        if (rtl && (width != s.X))
        {
            Position = new Float2(Position.X + s.X - width, Position.Y);
        }

        Size = new Float2(width, Diligent.Core.Math.Max(m_minSize.Y, s.Y + delta.Y));
    }

    private void Relayout()
    {
        Float2 s = Size;
        m_titleBar.Arrange(new Rect(0.0f, 0.0f, s.X, m_titleBarHeight));
        m_contentHost.Arrange(new Rect(0.0f, m_titleBarHeight, s.X,
            Diligent.Core.Math.Max(0.0f, s.Y - m_titleBarHeight)));

        bool rtl = IsRightToLeft;
        m_resizeGrip.Arrange(Rect.MirroredIn(
            new Rect(s.X - m_gripSize, s.Y - m_gripSize, m_gripSize, m_gripSize),
            new Rect(0.0f, 0.0f, s.X, s.Y), rtl));

        // Its cursor the way its corner resizes: bottom right, or bottom left right to left.
        m_resizeGrip.Cursor = rtl ? Cursor.NeswResize : Cursor.NwseResize;
        if ((GetChildIndex(m_resizeGrip) + 1) != ChildCount)
        {
            // Over the content.
            m_resizeGrip.ToFront();
        }
    }
}
