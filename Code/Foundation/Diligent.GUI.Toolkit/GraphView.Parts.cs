using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.GUI;

// The graph view's widgets: a pin's row, a node's header, a node, and a frame. The view fills each
// from the source and places them on the canvas.

/// What a pin or a node is to a link being dragged: nothing, a place it may end (lit), one it may
/// not (dimmed), or the one under the pointer that it would end at.
public enum GraphLinkState : byte
{
    None,
    Fits,
    Refused,
    Target,
}

public static partial class Toolkit
{
    /// Shows `state` as a class (`fits`, `refused` or `target`) for the sheet.
    public static void ShowLinkState(UIWidget widget, GraphLinkState state)
    {
        ArgumentNullException.ThrowIfNull(widget);

        widget.RemoveClass("fits");
        widget.RemoveClass("refused");
        widget.RemoveClass("target");
        if (state == GraphLinkState.Fits)
        {
            widget.AddClass("fits");
        }
        else if (state == GraphLinkState.Refused)
        {
            widget.AddClass("refused");
        }
        else if (state == GraphLinkState.Target)
        {
            widget.AddClass("target");
        }
    }
}

/// A pin's row in a node: its name, the pin drawn on the node's edge by the node.
[GuiReflect]
public partial class GraphPinRow : UIWidget
{
    private readonly Label m_name;

    private GraphLinkState m_linkState = GraphLinkState.None;
    private GraphId m_pin;
    private GraphPinDirection m_direction = GraphPinDirection.Input;
    private Color m_color;

    public GraphPinRow()
    {
        Tag = "graphpin";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.MinHeight = LayoutLength.Px(20.0f);
            });

            Padding = new Thickness(12.0f, 0.0f, 12.0f, 0.0f);
        }

        m_name = new Label
        {
            HitTestVisible = false,
        };

        // Its text reads as written; the row stays left to right.
        m_name.SetLayoutDirection(LayoutDirection.Auto);
        AddChild(m_name);
    }

    public GraphId PinId => m_pin;

    public GraphPinDirection PinDirection => m_direction;

    public Color TypeColor => m_color;

    public Label NameLabel => m_name;

    /// What it is to a link being dragged.
    public GraphLinkState LinkState
    {
        get => m_linkState;
        set
        {
            if (value == m_linkState)
            {
                return;
            }

            m_linkState = value;
            Toolkit.ShowLinkState(this, value);

            // The node draws its pins: up from the row through its column and the body.
            Node? node = this;
            for (int up = 0; (up < 3) && (node != null); up++)
            {
                node = node.Parent;
            }

            node?.Invalidate();
        }
    }

    public void Show(GraphPinInfo pin)
    {
        ArgumentNullException.ThrowIfNull(pin);

        m_pin = pin.Id;
        m_direction = pin.Direction;
        m_color = pin.TypeColor;
        m_name.Text = pin.Name;
        if (pin.Direction == GraphPinDirection.Output)
        {
            RemoveClass("input");
            AddClass("output");
        }
        else
        {
            RemoveClass("output");
            AddClass("input");
        }
    }
}

/// A node's header: its title and subtitle over the source's header colour.
[GuiReflect]
public partial class GraphNodeHeader : UIWidget
{
    private Color m_color = new Color(0.27f, 0.47f, 0.73f, 1.0f);

    public GraphNodeHeader()
    {
        Tag = "graphnodeheader";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.MinHeight = LayoutLength.Px(22.0f);
                s.JustifyContent = Justify.Center;
            });

            Padding = new Thickness(8.0f, 3.0f, 8.0f, 3.0f);
        }
    }

    public Color HeaderColor
    {
        get => m_color;
        set
        {
            if ((value.R == m_color.R) && (value.G == m_color.G) && (value.B == m_color.B)
                && (value.A == m_color.A))
            {
                return;
            }

            m_color = value;
            Invalidate();
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // Rounded as the node's top corners are, inside its border.
        CornerRadii radii = default;
        Node? node = Parent;
        if (node != null)
        {
            NodeBox box = node.Box;
            radii.TopLeft = CoreMath.Max(
                0.0f,
                box.Radii.TopLeft
                    - CoreMath.Max(box.BorderWidths.Top, box.BorderWidths.Left));
            radii.TopRight = CoreMath.Max(
                0.0f,
                box.Radii.TopRight
                    - CoreMath.Max(box.BorderWidths.Top, box.BorderWidths.Right));
        }

        ctx.VG.FillRoundedRect(
            new Rectangle(0.0f, 0.0f, Size.X, Size.Y), radii, m_color);
        base.OnDraw(ctx, localBounds);
    }
}

/// A node of a graph view: its header and a row per pin, inputs on its left and outputs on its
/// right in every language (the canvas's flow), each pin drawn on the node's edge. A view fills it
/// from the source.
[GuiReflect]
public partial class GraphNodeWidget : UIWidget
{
    public const float PinRadius = 4.5f;

    private readonly GraphNodeHeader m_header;
    private readonly Label m_title;
    private readonly Label m_subtitle;
    private readonly UIWidget m_body;
    private readonly UIWidget m_inputs;
    private readonly UIWidget m_outputs;
    private readonly List<GraphPinRow> m_inputRows = [];
    private readonly List<GraphPinRow> m_outputRows = [];

    private GraphId m_node;
    private bool m_selected;
    private bool m_highlighted;
    private GraphLinkState m_linkState = GraphLinkState.None;

    public GraphNodeWidget()
    {
        Tag = "graphnode";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.MinWidth = LayoutLength.Px(140.0f);
            });
        }

        m_header = new GraphNodeHeader();
        AddChild(m_header);
        m_title = new Label
        {
            HitTestVisible = false,
        };

        m_title.AddClass("title");
        m_header.AddChild(m_title);
        m_subtitle = new Label
        {
            HitTestVisible = false,
            Displayed = false,
        };

        m_subtitle.AddClass("subtitle");
        m_header.AddChild(m_subtitle);

        m_body = MakePart(this, "graphnodebody");
        using (new StyleWriteScope(m_body))
        {
            m_body.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.JustifyContent = Justify.SpaceBetween;
                s.ColumnGap = 8.0f;
            });

            m_body.Padding = new Thickness(0.0f, 4.0f, 0.0f, 4.0f);
        }

        m_body.SetLayoutDirection(LayoutDirection.LeftToRight);
        m_inputs = MakePart(m_body, "graphpins");
        m_inputs.AddClass("inputs");
        m_outputs = MakePart(m_body, "graphpins");
        m_outputs.AddClass("outputs");
        using (new StyleWriteScope(m_inputs))
        {
            m_inputs.EditLayoutStyle(s => s.Direction = FlexDirection.Column);
        }

        using (new StyleWriteScope(m_outputs))
        {
            m_outputs.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.AlignItems = Align.End;
            });
        }
    }

    public GraphId NodeId => m_node;

    /// Shown selected (the sheet's `graphnode.selected`).
    public bool IsSelected
    {
        get => m_selected;
        set
        {
            if (value == m_selected)
            {
                return;
            }

            m_selected = value;
            if (value)
            {
                AddClass("selected");
            }
            else
            {
                RemoveClass("selected");
            }
        }
    }

    /// Highlighted by the application (the sheet's `graphnode.highlighted`): a state machine's
    /// active state.
    public bool IsHighlighted
    {
        get => m_highlighted;
        set
        {
            if (value == m_highlighted)
            {
                return;
            }

            m_highlighted = value;
            if (value)
            {
                AddClass("highlighted");
            }
            else
            {
                RemoveClass("highlighted");
            }
        }
    }

    /// What the node is to a node link being dragged.
    public GraphLinkState LinkState
    {
        get => m_linkState;
        set
        {
            if (value == m_linkState)
            {
                return;
            }

            m_linkState = value;
            Toolkit.ShowLinkState(this, value);
        }
    }

    /// The pin rows, inputs then outputs.
    public int PinRowCount => m_inputRows.Count + m_outputRows.Count;

    public Label TitleLabel => m_title;

    public Label SubtitleLabel => m_subtitle;

    public GraphNodeHeader Header => m_header;

    /// Under the pin rows: where an application puts widgets of its own.
    public UIWidget Body => m_body;

    /// What it draws: its box and its pins over its edges.
    public override Rect InkBounds
    {
        get
        {
            Rect ink = base.InkBounds;
            const float reach = PinRadius + 3.0f;
            return new Rect(
                ink.X - reach, ink.Y, ink.Width + (2.0f * reach), ink.Height);
        }
    }

    /// Shows `node` (what changed since it last showed one).
    public void Show(GraphNodeInfo node)
    {
        ArgumentNullException.ThrowIfNull(node);

        m_node = node.Id;
        m_title.Text = node.Title;
        m_subtitle.Text = node.Subtitle;
        m_subtitle.Displayed = node.Subtitle.Length != 0;
        m_header.HeaderColor = node.HeaderColor;
        int inputs = 0;
        int outputs = 0;
        foreach (GraphPinInfo pin in node.Pins)
        {
            bool outward = pin.Direction == GraphPinDirection.Output;
            RowAt(
                outward ? m_outputRows : m_inputRows,
                outward ? m_outputs : m_inputs,
                outward ? outputs++ : inputs++).Show(pin);
        }

        Trim(m_inputRows, m_inputs, inputs);
        Trim(m_outputRows, m_outputs, outputs);
    }

    public GraphPinRow PinRowAt(int index) =>
        (index < m_inputRows.Count)
            ? m_inputRows[index]
            : m_outputRows[index - m_inputRows.Count];

    /// Where pin `pin` is drawn, in the node's own space (on its left edge for an input, its right
    /// for an output, across from its row's middle); false when it has no such pin.
    public bool PinPoint(GraphId pin, out Float2 outPoint)
    {
        outPoint = new Float2(0.0f, 0.0f);
        for (int side = 0; side < 2; side++)
        {
            bool output = side == 1;
            foreach (GraphPinRow row in output ? m_outputRows : m_inputRows)
            {
                if (row.PinId != pin)
                {
                    continue;
                }

                Float2 at = OffsetIn(row);
                outPoint = new Float2(
                    output ? Size.X : 0.0f, at.Y + (row.Size.Y * 0.5f));
                return true;
            }
        }

        return false;
    }

    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        for (int i = 0; i < PinRowCount; i++)
        {
            GraphPinRow row = PinRowAt(i);
            if (!PinPoint(row.PinId, out Float2 at))
            {
                continue;
            }

            // While a link is dragged: the pins it may end at ringed light, the one under the
            // pointer larger, the rest dimmed.
            GraphLinkState state = row.LinkState;
            float radius = (state == GraphLinkState.Target) ? (PinRadius + 2.0f) : PinRadius;
            Color ringColor = new Color(0.0f, 0.0f, 0.0f, 0.55f);
            Color color = row.TypeColor;
            if ((state == GraphLinkState.Fits) || (state == GraphLinkState.Target))
            {
                ringColor = new Color(1.0f, 1.0f, 1.0f, 0.9f);
            }
            else if (state == GraphLinkState.Refused)
            {
                color.A *= 0.3f;
                ringColor.A *= 0.3f;
            }

            PathBuilder ring = new PathBuilder();
            ShapeBuilder.BuildCircle(at, radius + 1.0f, ring);
            ctx.VG.FillPath(ring.ToPath(), ringColor);
            PathBuilder dot = new PathBuilder();
            ShapeBuilder.BuildCircle(at, radius, dot);
            ctx.VG.FillPath(dot.ToPath(), color);
        }
    }

    // A part it holds, the last child of `parent`.
    private static UIWidget MakePart(UIWidget parent, string tag)
    {
        UIWidget part = new UIWidget
        {
            Tag = tag,
        };

        parent.AddChild(part);
        return part;
    }

    private static void Trim(List<GraphPinRow> rows, UIWidget column, int count)
    {
        while (rows.Count > count)
        {
            GraphPinRow last = rows[^1];
            column.RemoveChild(last);
            rows.RemoveAt(rows.Count - 1);
        }
    }

    private static GraphPinRow RowAt(List<GraphPinRow> rows, UIWidget column, int index)
    {
        while (rows.Count <= index)
        {
            GraphPinRow row = new GraphPinRow();
            rows.Add(row);
            column.AddChild(row);
        }

        return rows[index];
    }

    // `inner`'s top-left in this node's space (nothing between them is transformed).
    private Float2 OffsetIn(Node inner)
    {
        Float2 at = new Float2(0.0f, 0.0f);
        for (Node? n = inner; (n != null) && (n != this); n = n.Parent)
        {
            at = new Float2(at.X + n.Position.X, at.Y + n.Position.Y);
        }

        return at;
    }
}

/// A frame of a graph view: its title and its body (a comment's), each edited in place by a double
/// click. The view draws its tinted box under the links; it holds the words over them.
[GuiReflect]
public partial class GraphFrameWidget : UIWidget
{
    public const float HeaderMin = 24.0f;

    private readonly EditableLabel m_title;
    private readonly UIWidget m_bodyBox;
    private readonly EditableLabel m_body;

    private GraphId m_frame;
    private bool m_selected;
    private GraphFrameCommitted? m_onCommitted;

    public GraphFrameWidget()
    {
        Tag = "graphframe";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.RowGap = 8.0f;
            });

            Padding = new Thickness(8.0f, 4.0f, 8.0f, 8.0f);
        }

        ClipChildren = true;
        m_title = new EditableLabel();
        m_title.AddClass("title");
        using (new StyleWriteScope(m_title))
        {
            m_title.EditLayoutStyle(s => s.Shrink = 0.0f);
        }

        AddChild(m_title);

        // The comment in the room the frame has left, as tall as its text and scrolled there when
        // longer (the wheel taken while it moves, then the view's again; while it is typed in, to
        // keep the caret in view).
        m_bodyBox = new UIWidget
        {
            Tag = "graphframebody",
        };

        using (new StyleWriteScope(m_bodyBox))
        {
            m_bodyBox.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.Grow = 1.0f;
                s.MinHeight = LayoutLength.Px(0.0f);
                s.OverflowY = Overflow.Auto;
            });
        }

        AddChild(m_bodyBox);
        m_body = new EditableLabel
        {
            IsMultiline = true,
            Displayed = false,
        };

        m_body.AddClass("body");
        m_bodyBox.AddChild(m_body);
        m_title.SetOnTextCommitted(text => m_onCommitted?.Invoke(m_frame, text, false));
        m_body.SetOnTextCommitted(text => m_onCommitted?.Invoke(m_frame, text, true));
    }

    public GraphId FrameId => m_frame;

    public EditableLabel TitleLabel => m_title;

    public EditableLabel BodyLabel => m_body;

    /// What scrolls a comment longer than the frame.
    public UIWidget BodyBox => m_bodyBox;

    /// How tall its title band is, in its own space: what a press moves it by.
    public float HeaderHeight =>
        CoreMath.Max(HeaderMin, m_title.Position.Y + m_title.Size.Y + 4.0f);

    /// Shown selected (the sheet's `graphframe.selected`).
    public bool IsSelected
    {
        get => m_selected;
        set
        {
            if (value == m_selected)
            {
                return;
            }

            m_selected = value;
            if (value)
            {
                AddClass("selected");
            }
            else
            {
                RemoveClass("selected");
            }
        }
    }

    public void Show(GraphFrameInfo frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        m_frame = frame.Id;
        if (!m_title.IsEditing)
        {
            m_title.Text = frame.Title;
        }

        if (!m_body.IsEditing)
        {
            m_body.Text = frame.Body;
            m_body.Displayed = frame.Body.Length != 0;
        }
    }

    /// Edits its body in place, shown while it does (a frame made a comment).
    public void EditBody()
    {
        m_body.Displayed = true;
        m_body.BeginEdit();
    }

    /// A title or a body (`body`) committed: the view's, to edit the frame through the source.
    public void SetOnCommitted(GraphFrameCommitted? callback) => m_onCommitted = callback;
}

/// A frame's title or body committed, as its widget tells the view.
public delegate void GraphFrameCommitted(GraphId frame, string text, bool body);
