using Diligent.Core;

namespace Diligent.GUI;

// A single-line editable text control, over the editing model and keys TextEditBase gives it. Its
// text sits on one line, centred down its height, and scrolls across to keep the caret in view;
// Return submits it. It may mask its text as a password.
//
// IT KEEPS ITS SCROLL AS A DISTANCE FROM THE INLINE START, not from the left, and converts
// whenever it touches the layout. In a right-to-left line the inline start IS the right, so a
// stored left offset would scroll the wrong way the moment the paragraph's direction changed under
// it; one stored inline offset behaves the same in both.
//
// AN UNFOCUSED FIELD RESTS ON ITS START. The Beef's comment gives the reason exactly: a value too
// long for the field shows its BEGINNING, so `-9.81` reads as -9.81 and not as `81`, wherever the
// caret happened to be left when focus went away.
//
// A SHORT LINE IS PLACED BY ITS ALIGNMENT AND A LONG ONE BY ITS SCROLL, which is why TextOrigin
// has two branches rather than one clamp: alignment only has meaning while there is slack, and a
// scroll only while there is overflow.
//
// `Start` AND `End` ALIGNMENT RESOLVE AGAINST THE LINE, NOT THE WIDGET. Slack asks the laid-out
// line which way it runs, because a field whose own direction is left-to-right can hold a
// right-to-left value, and the text should sit where its own script expects.
//
// THE VIEW IS THE CONTENT WIDTH LESS THE CARET, so a caret at the very end of a full line still
// has somewhere to draw instead of being clipped away at the edge.

[GuiReflect(true)]
public partial class TextField : TextEditBase
{
    private float m_scrollX;
    private bool m_password;

    public TextField()
    {
        Tag = "textfield";

        // What a screen reader takes it for.
        AccessRoleName = "textbox";

        // Its spaces as typed, on one line.
        ShownText.WhiteSpace = TextWhiteSpace.Pre;
        ShownText.SetAlignment(TextHAlign.Start, TextVAlign.Middle);
        HintText.SetAlignment(TextHAlign.Start, TextVAlign.Middle);
        using (new Node.StyleWriteScope(this))
        {
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }

        OnCommand(TextEditingKeys.TextSubmitCommand, (ref CommandEvent e) => Submit());
    }

    /// A password field draws a mark for each character and lets nothing out by copy or cut. Its
    /// value is not read out.
    [GuiProperty("password", GuiPropertyFlags.None, "secret")]
    public bool IsPassword
    {
        get => m_password;
        set
        {
            if (value == m_password)
            {
                return;
            }

            m_password = value;
            Model.CopyAllowed = !value;
            Synced();
        }
    }

    /// How far its text is scrolled across from its inline start, to keep the caret in view: from
    /// the left in a left-to-right line, from the right in a right-to-left one.
    public float ScrollX => m_scrollX;

    /// One line of its font, a field's usual width, when nothing sizes it.
    public override Float2 MeasureContent(Float2 available) =>
        new Float2(160.0f, (ShownText.Font != null) ? ShownText.LineHeight : 20.0f);

    /// Its line's baseline, where it draws its value, and its placeholder in the same font.
    public override float BaselineAt(Float2 size)
    {
        Thickness c = Chrome;
        return ShownText.FirstBaseline(new Rect(c.Left, c.Top,
            Math.Max(0.0f, size.X - c.TotalHorizontal),
            Math.Max(0.0f, size.Y - c.TotalVertical)));
    }

    protected override bool IsMasked => m_password;

    /// One line, unbounded.
    protected override TextLayout EditLayout() => ShownText.LayoutFor(default);

    /// The layout's origin. See the file comment on the two branches.
    protected override Float2 TextOrigin(Rect content)
    {
        Float2 origin = ShownText.Origin(new Rect(content.X, content.Y, 0.0f, content.Height));
        TextLayout layout = EditLayout();
        float view = View(content);
        if (layout.Width <= view)
        {
            return new Float2(origin.X + Slack(layout, view - layout.Width), origin.Y);
        }

        return new Float2(origin.X - ScrollFromLeft(layout, view), origin.Y);
    }

    /// Scrolls by the least that shows the caret, and no further than the text needs. See the
    /// file comment on an unfocused field.
    protected override void KeepCaretInView()
    {
        if (!IsFocused)
        {
            if (m_scrollX != 0.0f)
            {
                m_scrollX = 0.0f;
                Invalidate();
            }

            return;
        }

        TextLayout layout = EditLayout();
        float view = View(EditBounds());
        float caret = layout.CaretX(DisplayCaret());
        float before = m_scrollX;

        float left = ScrollFromLeft(layout, view);
        if (caret - left > view)
        {
            left = caret - view;
        }

        if (caret < left)
        {
            left = caret;
        }

        float range = Math.Max(0.0f, layout.Width - view);
        left = Math.Clamp(left, 0.0f, range);
        m_scrollX = RunsRightToLeft(layout) ? range - left : left;
        if (m_scrollX != before)
        {
            Invalidate();
        }
    }

    /// The width a line may use. See the file comment on the caret's room.
    private static float View(Rect content) => Math.Max(0.0f, content.Width - CaretWidth);

    /// Whether the line's paragraph runs right to left, taking the field's own way while it is
    /// empty.
    private bool RunsRightToLeft(TextLayout layout) =>
        (layout.Lines.Count == 0) ? IsRightToLeft : layout.Lines[0].RightToLeft;

    /// The scroll as the layout moves left, from the inline-start scroll it keeps. See the file
    /// comment.
    private float ScrollFromLeft(TextLayout layout, float view)
    {
        float range = Math.Max(0.0f, layout.Width - view);
        float fromStart = Math.Clamp(m_scrollX, 0.0f, range);
        return RunsRightToLeft(layout) ? range - fromStart : fromStart;
    }

    /// How far a short line sits from the left, of the `slack` it leaves. See the file comment on
    /// resolving Start and End against the line.
    private float Slack(TextLayout layout, float slack)
    {
        TextHAlign align = ShownText.HAlign;
        if (align == TextHAlign.Start)
        {
            align = RunsRightToLeft(layout) ? TextHAlign.Right : TextHAlign.Left;
        }
        else if (align == TextHAlign.End)
        {
            align = RunsRightToLeft(layout) ? TextHAlign.Left : TextHAlign.Right;
        }

        return (align == TextHAlign.Center)
            ? slack * 0.5f
            : ((align == TextHAlign.Right) ? slack : 0.0f);
    }
}
