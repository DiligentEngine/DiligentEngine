using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Expander: a header that shows or hides its content, HTML's details element. Its header is a
// button (the button core's) with a disclosure chevron for its indicator and the expander's
// `title` for its text; activating it toggles `open`, and each change reports `toggle` (a
// ToggleEvent). Expanders of one `name` in one GUI are exclusive, as HTML's are: opening one
// closes the others. Content can be built on first open (a factory), and with `animate` it opens
// and closes by easing its height through a clip. Markup's children are its content.

/// An expander's header: a button whose indicator is the disclosure chevron
/// (`expanderheader::chevron` its colour), pointing down while its expander is open.
[GuiReflect]
public partial class ExpanderHeader : ButtonBase
{
    private bool m_open;

    public ExpanderHeader()
    {
        Tag = "expanderheader";
        using (new StyleWriteScope(this))
        {
            // Its text beside its indicator.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }

        MakeIndicator();
    }

    protected override Float2 IndicatorSize => new Float2(12.0f, 12.0f);

    public void SetOpenShown(bool open)
    {
        m_open = open;
        IndicatorPart?.Invalidate();
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("chevron");
    }

    // A drag resting on a closed header opens its expander.
    protected override bool OnDragHoverOpen(Float2 local)
    {
        if (m_open)
        {
            return false;
        }

        _ = ActivateAsClick();
        return true;
    }

    protected override void DrawIndicator(DrawContext ctx, Rect area)
    {
        PartStyle chevron = GetPartStyle("chevron");
        Color color = chevron.HasBackground
            ? chevron.Box.BackgroundColor
            : new Color(0.80f, 0.84f, 0.90f, 1.0f);

        color.A *= chevron.Opacity;
        Disclosure.Draw(ctx, area, m_open, color, IsRightToLeft);
    }
}

[GuiReflect(true)]
public partial class Expander : UIWidget
{
    /// How long the height takes to ease open or closed.
    private const float RevealSeconds = 0.18f;

    private readonly ExpanderHeader m_header;
    private readonly Panel m_clip;
    private readonly Panel m_content;

    /// What bindings reading `open` follow.
    private readonly Observable m_openChanged = new Observable();

    private string m_name = string.Empty;
    private bool m_open;
    private bool m_animated;
    private bool m_animating;
    private float m_reveal;
    private System.Action<Node>? m_factory;
    private System.Action<bool>? m_onToggled;

    public Expander()
    {
        Tag = "expander";

        // What a screen reader takes it for.
        AccessRoleName = "group";

        m_header = new ExpanderHeader();
        m_header.SetOnClick(() => Open = !m_open);
        AddChild(m_header);

        // The content sits in a clip, which an animation sizes; the content keeps its own height.
        m_clip = new Panel
        {
            ClipChildren = true,
            Displayed = false,
        };

        AddChild(m_clip);

        m_content = new Panel
        {
            // A sheet's `expander > * > expandercontent`.
            Tag = "expandercontent",
        };

        m_content.EditLayoutStyle(s => s.Shrink = 0.0f);
        m_clip.AddChild(m_content);
    }

    /// Its header's text.
    [GuiProperty("title", GuiPropertyFlags.None, "name")]
    public string Title
    {
        get => m_header.Text;
        set => m_header.Text = value;
    }

    /// Open, its content shown; each change, the user's or code's, reports `toggle`, as the details
    /// element does. Read, it is a read a binding records.
    [GuiProperty("open", GuiPropertyFlags.TwoWay, "expanded")]
    public bool Open
    {
        get
        {
            m_openChanged.Track();
            return m_open;
        }

        set => SetOpen(value);
    }

    /// Its group's name: expanders of one name in one GUI open one at a time.
    [GuiProperty("name")]
    public string Name
    {
        get => m_name;
        set => m_name = value ?? string.Empty;
    }

    /// Opens and closes by easing its height (instead of at once).
    [GuiProperty("animate")]
    public bool Animated
    {
        get => m_animated;
        set => m_animated = value;
    }

    public ExpanderHeader Header => m_header;

    /// What holds its content (markup's children go here).
    public Node Content => m_content;

    public override Node ChildHost => m_content;

    /// How far open its height is, 0 to 1 (1 when not animating).
    public float Reveal => m_reveal;

    // :checked when open.
    public override uint WidgetStateFlags => m_open ? WidgetStates.Checked : WidgetStates.None;

    public void Toggle() => SetOpen(!m_open);

    /// Builds the content the first time it opens (a heavy panel left unbuilt until wanted).
    public void SetContentFactory(System.Action<Node>? factory) => m_factory = factory;

    /// Each change of `open` (the user's or code's).
    public void SetOnToggled(System.Action<bool>? callback) => m_onToggled = callback;

    private void SetOpen(bool open)
    {
        if (open == m_open)
        {
            return;
        }

        m_open = open;
        m_openChanged.Notify();
        m_header.SetOpenShown(open);

        // `expander:checked` styles an open one.
        MarkStyleStateDirty(StateChecked);

        if (open)
        {
            if (m_factory != null)
            {
                System.Action<Node> factory = m_factory;
                m_factory = null;
                factory(m_content);
            }

            // One of a named group open: the others close.
            if (m_name.Length != 0)
            {
                CloseNamed(RootNode);
            }
        }

        if (m_animated && (ActionManager != null))
        {
            AnimateHeight();
        }
        else
        {
            m_reveal = open ? 1.0f : 0.0f;
            m_clip.EditLayoutStyle(s => s.Height = new LayoutLength());
            m_clip.Displayed = open;
        }

        m_onToggled?.Invoke(open);
        SendEvent(new ToggleEvent(this, open, PopupCloseReason.Code));
    }

    private void CloseNamed(Node node)
    {
        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            if ((child is Expander other) && !ReferenceEquals(other, this) && other.m_open
                && string.Equals(other.m_name, m_name, StringComparison.Ordinal))
            {
                other.SetOpen(false);
            }

            CloseNamed(child);
        }
    }

    // The clip's height eases from where it is toward the content's (open) or nothing (closed);
    // open, the clip then gives the content its own height again.
    private void AnimateHeight()
    {
        m_clip.Displayed = true;
        if (m_animating)
        {
            return;
        }

        m_animating = true;
        RunAction(new TickAction(elapsed =>
        {
            float step = (float)elapsed.TotalSeconds / RevealSeconds;
            m_reveal = m_open
                ? Diligent.Core.Math.Min(1.0f, m_reveal + step)
                : Diligent.Core.Math.Max(0.0f, m_reveal - step);

            // Smoothstep.
            float eased = m_reveal * m_reveal * (3.0f - (2.0f * m_reveal));

            float full = m_content.Size.Y;
            bool done = m_open ? (m_reveal >= 1.0f) : (m_reveal <= 0.0f);
            bool natural = done && m_open;
            m_clip.EditLayoutStyle(s => s.Height = natural
                ? new LayoutLength()
                : LayoutLength.Px(full * eased));

            if (!done)
            {
                return true;
            }

            if (!m_open)
            {
                m_clip.Displayed = false;
            }

            m_animating = false;
            return false;
        }));
    }
}
