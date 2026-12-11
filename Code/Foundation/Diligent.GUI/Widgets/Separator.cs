using System;
using Diligent.Core;

namespace Diligent.GUI;

// Separator and Spacer: the two pieces a row or a column of controls is spaced with. Each takes its
// orientation from its parent's flex direction, so the same element is a vertical rule in a
// toolbar's row and a horizontal one in a menu's column. A separator is a line as thick as its
// `thickness` and the colour of its background (a sheet's `separator { background-color }`, else a
// quiet grey of its own), stretched across the line it is in. A spacer takes the room left
// (flexible, the default) or a fixed `size` along the line.

/// What Separator.cs keeps out of the public surface.
internal static partial class SeparatorDetail
{
    // Along a row (its parent lays out across): a separator stands up, a spacer runs across.
    public static bool InRow(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Node? parent = node.Parent;
        if (parent == null)
        {
            return false;
        }

        FlexDirection d = parent.LayoutStyle.Direction;
        return (d == FlexDirection.Row) || (d == FlexDirection.RowReverse);
    }
}

[GuiReflect(true)]
public partial class Separator : UIWidget
{
    private float m_thickness = 1.0f;
    private Color m_color = new Color(0.50f, 0.54f, 0.60f, 0.35f);

    public Separator()
    {
        Tag = "separator";

        // What a screen reader takes it for.
        AccessRoleName = "separator";

        HitTestVisible = false;

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                // Across the whole line, even in a centred row.
                s.AlignSelf = Align.Stretch;
                s.Shrink = 0.0f;
            });
        }
    }

    /// How thick its line is (the sheet's `thickness`).
    [GuiProperty("thickness")]
    public float Thickness
    {
        get => m_thickness;
        set
        {
            m_thickness = Diligent.Core.Math.Max(0.0f, value);
            RequestLayout();
        }
    }

    /// Whether it stands up (in a row) or lies across (in a column).
    public bool IsVertical => SeparatorDetail.InRow(this);

    public override Float2 MeasureContent(Float2 available) =>
        IsVertical ? new Float2(m_thickness, 0.0f) : new Float2(0.0f, m_thickness);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        // The sheet's background is the line, drawn as its box.
        if ((Box.BackgroundColor.A > 0.0f) || (Box.Layers.Count != 0))
        {
            return;
        }

        Rect line = ContentBounds;
        NodeBox.FilledBox(m_color, new NodeBox()).DrawUnder(ctx, line);
    }
}

[GuiReflect(true)]
public partial class Spacer : UIWidget
{
    private float m_space;

    public Spacer()
    {
        Tag = "spacer";
        HitTestVisible = false;
        using (new StyleWriteScope(this))
        {
            ApplySize();
        }
    }

    /// A fixed length along the line (0: it takes the room left). Markup's and a sheet's `size`
    /// (Size is the node's own).
    [GuiProperty("size")]
    public float Space
    {
        get => m_space;
        set
        {
            m_space = Diligent.Core.Math.Max(0.0f, value);
            using (new StyleWriteScope(this))
            {
                ApplySize();
            }
        }
    }

    public override Float2 MeasureContent(Float2 available) =>
        SeparatorDetail.InRow(this) ? new Float2(m_space, 0.0f) : new Float2(0.0f, m_space);

    private void ApplySize()
    {
        bool flexible = m_space <= 0.0f;
        EditLayoutStyle(s =>
        {
            s.Grow = flexible ? 1.0f : 0.0f;
            s.Shrink = flexible ? 1.0f : 0.0f;
        });

        RequestLayout();
    }
}
