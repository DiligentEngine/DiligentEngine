using System;
using System.Collections.Generic;
using ItemId = System.UInt64;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The property grid's rows: what the grid keeps per row, the flat model the item view reads, the
// split handle dragged at any row's label boundary, a list element's grip, a category's header and
// a property's row (its chevron, name, editor, note and summary).

/// One row of a grid: a category's header, or a property (a group, or a value with its editor). A
/// class: it owns its path and its info; Set copies another into it.
public sealed class PropertyRow
{
    /// A category's: `#` and its name.
    public string Path { get; set; } = string.Empty;

    /// A category's: its name as Name.
    public PropertyInfo Info { get; } = new PropertyInfo();

    public bool Category { get; set; }

    public bool HasChildren { get; set; }

    public bool Open { get; set; }

    public int Depth { get; set; }

    /// Its pool: an editor's type, or a header's.
    public uint Type { get; set; }

    public ItemId Id { get; set; } = IModel.NoItem;

    /// An element of a list: its index, and what its list allows.
    public bool Element { get; set; }

    public int Index { get; set; }

    public byte ListOps { get; set; }

    /// An element's: how many its list shows.
    public int Count { get; set; }

    /// The property it shows, in the grid's tree (-1: none).
    public int Node { get; set; } = -1;

    public void Set(PropertyRow other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Path = other.Path;
        Info.Set(other.Info);
        Category = other.Category;
        HasChildren = other.HasChildren;
        Open = other.Open;
        Depth = other.Depth;
        Type = other.Type;
        Id = other.Id;
        Element = other.Element;
        Index = other.Index;
        ListOps = other.ListOps;
        Count = other.Count;
        Node = other.Node;
    }
}

/// What PropertyGrid keeps out of the public surface.
internal static class PropertyGridDetail
{
    // The grid's rows as the item view's flat model.
    internal sealed class PropertyRowModel : IModel
    {
        private readonly Dictionary<ItemId, int> m_rowOfId = [];
        private List<PropertyRow> m_rows = [];

        public List<PropertyRow> Rows => m_rows;

        public void SetRows(List<PropertyRow> rows)
        {
            m_rows = rows;
            m_rowOfId.Clear();
            for (int i = 0; i < m_rows.Count; i++)
            {
                m_rowOfId[m_rows[i].Id] = i;
            }

            NotifyReset();
        }

        public void ValuesChanged()
        {
            if (m_rows.Count != 0)
            {
                NotifyRowsChanged(new ModelIndex(), 0, m_rows.Count);
            }
        }

        public override int RowCount(ModelIndex parent) => parent.IsValid ? 0 : m_rows.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            IsValidIndex(index) ? new Variant(m_rows[index.Row].Info.ShownName) : default;

        public override ItemId IdOf(ModelIndex index) =>
            IsValidIndex(index) ? m_rows[index.Row].Id : NoItem;

        public override ModelIndex IndexOfId(ItemId id) =>
            m_rowOfId.TryGetValue(id, out int row)
                ? ModelIndex.Make(row)
                : new ModelIndex();
    }
}

/// The thin strip at a row's label boundary: dragged, it moves every row's split.
[GuiReflect]
public partial class PropertySplitHandle : UIWidget
{
    // The grid it belongs to, which outlives it.
    private readonly PropertyGrid m_grid;

    private bool m_dragging;

    public PropertySplitHandle(PropertyGrid grid)
    {
        m_grid = grid;
        Tag = "propertysplit";
        Cursor = Cursor.EwResize;
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_dragging = true;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        // The pointer's place across the grid's rows, from their inline start.
        Rect rows = m_grid.ContentBounds;

        // Events come in screen space.
        Float2 at = m_grid.ConvertToNodeSpace(e.Position);
        float x = at.X - rows.X;
        if (m_grid.IsRightToLeft)
        {
            x = rows.Width - x;
        }

        if (rows.Width > 0.0f)
        {
            m_grid.LabelRatio = x / rows.Width;
        }
    }

    protected override void OnMouseUp(MouseEvent e) => m_dragging = false;

    protected override void OnPointerCancel(MouseEvent e) => m_dragging = false;
}

/// A list element's grip: dragged, it moves the element to another place in its list.
[GuiReflect]
public partial class PropertyGrip : UIWidget
{
    private readonly PropertyGrid m_grid;

    private string m_path = string.Empty;
    private bool m_dragging;

    public PropertyGrip(PropertyGrid grid)
    {
        m_grid = grid;
        Tag = "propertygrip";
        Cursor = Cursor.Grab;
    }

    public string Path
    {
        get => m_path;
        set => m_path = value ?? string.Empty;
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // Two columns of three dots.
        PartStyle dots = GetPartStyle("dots");
        Color color = dots.HasBackground
            ? dots.Box.BackgroundColor
            : new Color(0.55f, 0.58f, 0.62f, 1.0f);
        color.A *= dots.Opacity;
        float cx = localBounds.X + (localBounds.Width * 0.5f);
        float cy = localBounds.Y + (localBounds.Height * 0.5f);
        for (int col = 0; col < 2; col++)
        {
            for (int row = -1; row <= 1; row++)
            {
                ctx.VG.FillRect(
                    new Rectangle(
                        cx - 3.0f + ((float)col * 4.0f),
                        cy - 1.0f + ((float)row * 4.0f),
                        2.0f,
                        2.0f),
                    color);
            }
        }
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("dots");
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_dragging = true;
        Cursor = Cursor.Grabbing;
        m_grid.BeginReorder(m_path);
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_dragging)
        {
            m_grid.MoveReorder(e.Position);
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        if (!m_dragging)
        {
            return;
        }

        m_dragging = false;
        Cursor = Cursor.Grab;
        m_grid.EndReorder(true);
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        if (!m_dragging)
        {
            return;
        }

        m_dragging = false;
        Cursor = Cursor.Grab;
        m_grid.EndReorder(false);
    }
}

/// A category's header: its chevron and its name across the row.
[GuiReflect]
public partial class PropertyCategoryContent : UIWidget
{
    private readonly PropertyGrid m_grid;
    private readonly TreeArrow m_arrow;
    private readonly Label m_label;

    private string m_path = string.Empty;

    public PropertyCategoryContent(PropertyGrid grid)
    {
        m_grid = grid;
        Tag = "propertycategory";
        m_arrow = new TreeArrow();
        m_arrow.SetOnClicked(() => m_grid.ToggleOpen(m_path));
        AddChild(m_arrow);
        m_label = new Label();
        m_label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        m_label.HitTestVisible = false;
        AddChild(m_label);
    }

    public string Path => m_path;

    public Label Label => m_label;

    public void Show(PropertyRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        m_path = row.Path;
        m_arrow.Expanded = row.Open;
        m_label.Text = row.Info.ShownName;
    }

    /// Takes the width it is given; asked with none to give, wants none (see PropertyRowContent).
    public override Float2 MeasureContent(Float2 available) =>
        new Float2(
            LayoutConstraints.IsUnbounded(available.X) ? 0.0f : available.X,
            PropertyRowContent.LineOf(this));

    public override void OnLayout()
    {
        Rect box = ContentBounds;
        bool rtl = IsRightToLeft;
        float arrow = m_grid.ArrowSize;
        m_arrow.Arrange(
            Rect.MirroredIn(new Rect(box.X, box.Y, arrow, box.Height), box, rtl));
        m_label.Arrange(
            Rect.MirroredIn(
                new Rect(
                    box.X + arrow + 2.0f,
                    box.Y,
                    CoreMath.Max(0.0f, box.Width - arrow - 2.0f),
                    box.Height),
                box,
                rtl));
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_grid.ToggleOpen(m_path);
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_label);
}

/// A property's row: indented by its depth, a group's chevron, its name (its description the
/// tooltip), the split, and its editor (none for a group). A row whose info has a Note shows it
/// after its editor, which then leaves the note its own width. A row is one line high (its row's
/// min-height when a sheet gives one, the density's), or as tall as a multi-line editor measures,
/// its name in the first line.
[GuiReflect]
public partial class PropertyRowContent : UIWidget
{
    /// A line's height when no sheet gives the row a min-height.
    public const float Line = 24.0f;

    private const float GripWidth = 12.0f;

    private readonly PropertyGrid m_grid;
    private readonly TreeArrow m_arrow;
    private readonly Label m_label;

    /// A closed group's line (its info's Summary), where an editor would be.
    private readonly Label m_summary;

    /// Its info's Note, after the editor.
    private readonly Label m_note;

    private readonly PropertySplitHandle m_split;
    private readonly PropertyGrip m_grip;
    private readonly PropertyEditor? m_editor;

    private string m_path = string.Empty;
    private string m_description = string.Empty;
    private int m_depth;

    // An element its list lets move: its grip shows.
    private bool m_movable;
    private bool m_changed;

    /// `editor` (null for a group's row).
    public PropertyRowContent(PropertyGrid grid, PropertyEditor? editor)
    {
        m_grid = grid;
        m_editor = editor;
        Tag = "propertyrowcontent";
        m_arrow = new TreeArrow();
        m_arrow.SetOnClicked(() => m_grid.ToggleOpen(m_path));
        AddChild(m_arrow);
        m_label = new Label
        {
            Tag = "propertyname",
        };

        m_label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        using (new StyleWriteScope(m_label))
        {
            // A name longer than its column ends in an ellipsis rather than running under the
            // editor (a default: a sheet's text-overflow wins).
            m_label.TextOverflow = TextOverflow.Ellipsis;
        }

        m_label.HitTestVisible = false;
        AddChild(m_label);
        m_summary = new Label
        {
            Tag = "propertysummary",
        };

        m_summary.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        using (new StyleWriteScope(m_summary))
        {
            m_summary.TextOverflow = TextOverflow.Ellipsis;
        }

        m_summary.HitTestVisible = false;
        m_summary.Displayed = false;
        AddChild(m_summary);
        if (m_editor != null)
        {
            AddChild(m_editor);
        }

        // A note (its info's Note) after the editor: what the value does here, or why it is read
        // only.
        m_note = new Label
        {
            Tag = "propertynote",
        };

        m_note.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        using (new StyleWriteScope(m_note))
        {
            m_note.TextOverflow = TextOverflow.Ellipsis;
        }

        m_note.HitTestVisible = false;
        m_note.Displayed = false;
        AddChild(m_note);
        m_grip = new PropertyGrip(grid);
        AddChild(m_grip);
        m_split = new PropertySplitHandle(grid);

        // Last: over the editor's edge.
        AddChild(m_split);
    }

    public string Path => m_path;

    public PropertyEditor? Editor => m_editor;

    public Label Label => m_label;

    public Label Summary => m_summary;

    public Label Note => m_note;

    public PropertySplitHandle SplitHandle => m_split;

    public PropertyGrip Grip => m_grip;

    /// Marked: an object's value here, or under here, differs from its default.
    public bool IsChanged
    {
        get => m_changed;
        set
        {
            if (value == m_changed)
            {
                return;
            }

            m_changed = value;
            if (value)
            {
                AddClass("changed");
            }
            else
            {
                RemoveClass("changed");
            }

            Invalidate();
        }
    }

    public override string TooltipText => m_description;

    private bool Multiline => (m_editor != null) && m_editor.IsMultiline;

    /// A line's height for `content`: its row's min-height from the sheet, or Line without one.
    public static float LineOf(Node content)
    {
        ArgumentNullException.ThrowIfNull(content);

        Node? row = content.Parent;
        if (row == null)
        {
            return Line;
        }

        float? min = row.LayoutStyle.MinHeight.Resolve(-1.0f);
        return (min.HasValue && (min.Value > 0.0f)) ? min.Value : Line;
    }

    public void Show(PropertyRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        // This row's own layout reads its depth and whether its grip shows; its parts ask for
        // layout themselves when what they show changes. A row bound again to the same property,
        // as every row is when the grid reads its source again, so asks for none.
        bool movable = row.Element && ((row.ListOps & Toolkit.PropertyListMove) != 0)
            && (row.Count > 1);
        bool placed = (m_depth != row.Depth) || (m_movable != movable);
        m_path = row.Path;
        m_depth = row.Depth;
        m_description = row.Info.Description;
        m_arrow.Visible = row.HasChildren;
        m_arrow.Expanded = row.Open;
        m_label.Text = row.Info.ShownName;
        bool says = row.HasChildren && !row.Open && (row.Info.Summary.Length != 0);
        m_summary.Displayed = says;
        if (says)
        {
            m_summary.Text = row.Info.Summary;
        }

        bool notes = (m_editor != null) && (row.Info.Note.Length != 0);
        m_note.Displayed = notes;
        if (notes)
        {
            m_note.Text = row.Info.Note;
        }

        m_movable = movable;
        m_grip.Displayed = m_movable;
        m_grip.Path = row.Path;
        if (placed)
        {
            RequestLayout();
        }
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("marker");
    }

    /// Only a multi-line editor is measured; any other row is a line, whatever its editor's own
    /// height, so measuring the rows in view costs nothing on each refresh.
    public override Float2 MeasureContent(Float2 available)
    {
        float height = LineOf(this);
        if (Multiline && (available.X > 0.0f) && !LayoutConstraints.IsUnbounded(available.X))
        {
            float split = CoreMath.Floor(available.X * m_grid.LabelRatio);
            float room = CoreMath.Max(0.0f, available.X - split - 2.0f);
            LayoutConstraints within = new LayoutConstraints(
                new Float2(room, 0.0f),
                new Float2(room, LayoutConstraints.Unbounded),
                new Float2(room, -1.0f),
                false,
                false);
            height = CoreMath.Max(height, m_editor!.Measure(within).Y + 2.0f);
        }

        // A row takes the width it is given. Asked with none to give (a flex row finding its
        // children's own widths), it wants none: the unbounded width would ask its column for all
        // there is, and the column would be shrunk back to nothing.
        return new Float2(
            LayoutConstraints.IsUnbounded(available.X) ? 0.0f : available.X, height);
    }

    public override void OnLayout()
    {
        Rect box = ContentBounds;
        bool rtl = IsRightToLeft;
        float split = CoreMath.Floor(box.Width * m_grid.LabelRatio);
        float indent = (float)m_depth * m_grid.IndentWidth;
        float arrow = m_grid.ArrowSize;

        // The name, chevron, grip, note and summary sit in the first line; only a multi-line
        // editor takes the row's whole height.
        float line = Multiline ? CoreMath.Min(box.Height, LineOf(this)) : box.Height;
        m_arrow.Arrange(
            Rect.MirroredIn(new Rect(box.X + indent, box.Y, arrow, line), box, rtl));
        if (m_movable)
        {
            // In the indent before the element.
            m_grip.Arrange(
                Rect.MirroredIn(
                    new Rect(
                        box.X + CoreMath.Max(0.0f, indent - GripWidth),
                        box.Y,
                        GripWidth,
                        line),
                    box,
                    rtl));
        }

        float textX = indent + arrow + 2.0f;
        m_label.Arrange(
            Rect.MirroredIn(
                new Rect(
                    box.X + textX,
                    box.Y,
                    CoreMath.Max(0.0f, split - textX - 4.0f),
                    line),
                box,
                rtl));
        if (m_editor != null)
        {
            float room = CoreMath.Max(0.0f, box.Width - split - 2.0f);
            float height = CoreMath.Max(0.0f, box.Height - 2.0f);

            // With a note, the note takes its own width (up to most of the column) and the editor
            // at most its own of the rest, the note after it; without one, the editor takes it
            // all.
            float width = room;
            if (m_note.Displayed)
            {
                LayoutConstraints within = new LayoutConstraints(
                    new Float2(0.0f, 0.0f),
                    new Float2(room, height),
                    new Float2(room, -1.0f),
                    false,
                    false);
                float note = CoreMath.Min(m_note.Measure(within).X, room * 0.6f);
                width = CoreMath.Max(
                    0.0f, CoreMath.Min(m_editor.Measure(within).X, room - note - 8.0f));
            }

            m_editor.Arrange(
                Rect.MirroredIn(
                    new Rect(box.X + split + 2.0f, box.Y + 1.0f, width, height), box, rtl));
            if (m_note.Displayed)
            {
                m_note.Arrange(
                    Rect.MirroredIn(
                        new Rect(
                            box.X + split + 2.0f + width + 8.0f,
                            box.Y,
                            CoreMath.Max(0.0f, room - width - 8.0f),
                            line),
                        box,
                        rtl));
            }
        }

        if (m_summary.Displayed)
        {
            m_summary.Arrange(
                Rect.MirroredIn(
                    new Rect(
                        box.X + split + 4.0f,
                        box.Y,
                        CoreMath.Max(0.0f, box.Width - split - 8.0f),
                        line),
                    box,
                    rtl));
        }

        m_split.Arrange(
            Rect.MirroredIn(
                new Rect(box.X + split - 3.0f, box.Y, 6.0f, box.Height), box, rtl));
    }

    // The changed marker: a bar at the row's inline start, `::marker`'s colour.
    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        if (!m_changed)
        {
            return;
        }

        PartStyle marker = GetPartStyle("marker");
        Color color = marker.HasBackground
            ? marker.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);
        color.A *= marker.Opacity;
        Rect bar = Rect.MirroredIn(
            new Rect(
                localBounds.X,
                localBounds.Y + 2.0f,
                3.0f,
                CoreMath.Max(0.0f, localBounds.Height - 4.0f)),
            localBounds,
            IsRightToLeft);
        ctx.VG.FillRect(bar.ToRectangle(), color);
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_label);
        ShareTextStyle(m_summary);
        ShareTextStyle(m_note);
        if (m_editor != null)
        {
            ShareTextStyle(m_editor);
        }
    }
}
