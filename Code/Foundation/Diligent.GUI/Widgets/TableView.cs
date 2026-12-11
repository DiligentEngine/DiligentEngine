using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// A virtualised table over a model. ItemView realises its rows; a row's content is one cell per
// column. Its header shows the column names and stays at the top while the rows scroll under it,
// and across with them.
//
// COLUMNS ARE PIXELS, A PERCENTAGE, OR AUTO, and an auto column takes an equal share of what is
// left. No column goes below the minimum, which is why the columns may come out WIDER than the
// view: the minimum wins over the share, and the surplus becomes sideways scroll rather than a
// squeeze.
//
// THE HEADER IS A DECORATION, NOT A ROW. It is arranged in OnLayoutDecorations at the top of the
// content box offset by the scroll, so it holds still vertically while moving across with the
// columns, and it is brought to front each layout so it is both drawn and pressed over the rows.
//
// WIDTHS ARE RECOMPUTED FROM THE ROW WIDTH, and a change relays the rows' cells even when the
// ROW's own width did not change. One column narrowing and an auto one widening leaves the total
// identical, so nothing else would notice; the cells inside would then be placed by stale widths.
//
// A PRESS NEAR A HEADER CELL'S INLINE END RESIZES, and suppresses the click so no sort follows.
// OwnsPressDrag reports the same region, so a drag starting there belongs to the cell rather than
// being offered to whatever holds the table.
//
// HEADER CELLS ARE KEPT WHILE THE COLUMNS STAY. SyncHeader only adds and removes, so a press on a
// cell that sorts does not free the cell under the pointer mid-event.
//
// MARKUP'S ROWS KEEP THEIR ITEMS, because a script that added a row may set its cells afterwards
// through the handle it holds; each item's change callback writes into the row it was given.
//
// A CELL THAT LOOKS LIKE A NUMBER IS KEPT AS ONE, so a sort orders by value rather than by text.
// Its own model sits behind a sorting proxy for exactly that reason.

// A column's header cell: a click reports its column; a drag from its inline-end edge resizes the
// column; the sorted column's cell shows which way, a triangle, up ascending.
public partial class TableHeaderCell : Label
{
    /// How near its inline-end edge a press resizes.
    private const float Grip = 5.0f;

    /// The view whose header holds it.
    private readonly TableView m_table;

    private int m_column;
    private bool m_resizing;
    private float m_pressX;
    private float m_startWidth;

    public TableHeaderCell(TableView table)
    {
        ArgumentNullException.ThrowIfNull(table);

        m_table = table;
        Tag = "tableheadercell";
        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
            Padding = new Thickness(8.0f, 0.0f, 8.0f, 0.0f);
        }
    }

    public int Column
    {
        get => m_column;
        set => m_column = value;
    }

    public bool IsResizing => m_resizing;

    /// A press on its inline-end edge resizes its column, so a drag from what holds it is not
    /// offered.
    public override bool OwnsPressDrag(Float2 local) => OnGripAt(local.X);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        if ((m_table.SortColumn != m_column) || (m_table.SortOrder == SortOrder.None))
        {
            return;
        }

        // A small triangle at its inline end, up for ascending, down for descending.
        Rect box = ContentBounds;
        const float S = 4.0f;
        float cx = Rect.MirroredX(box.X + box.Width - S, box, IsRightToLeft);
        float cy = box.Y + (box.Height * 0.5f);
        float dir = (m_table.SortOrder == SortOrder.Ascending) ? -1.0f : 1.0f;

        PathBuilder pb = new PathBuilder();
        pb.MoveTo(cx - S, cy - (dir * S * 0.5f));
        pb.LineTo(cx + S, cy - (dir * S * 0.5f));
        pb.LineTo(cx, cy + (dir * S * 0.5f));
        pb.Close();
        ctx.VG.FillPath(pb.ToPath(), TextColor);
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Button != MouseButton.Left) || !OnGrip(e.Position))
        {
            return;
        }

        // On its edge: a resize, not a click, so no sort follows.
        e.Handled = true;
        m_resizing = true;
        m_pressX = e.Position.X;
        m_startWidth = m_table.GetColumnWidth(m_column);
        EventDispatcher?.SuppressClick();
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_resizing)
        {
            // Pulled toward the inline end, it widens.
            float dx = e.Position.X - m_pressX;
            m_table.ResizeColumn(m_column, m_startWidth + (IsRightToLeft ? -dx : dx));
            return;
        }

        // The edge says it resizes.
        Cursor = OnGrip(e.Position) ? Cursor.EwResize : Cursor.Auto;
    }

    protected override void OnMouseUp(MouseEvent e) => m_resizing = false;

    protected override void OnPointerCancel(MouseEvent e) => m_resizing = false;

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        m_table.HeaderClicked(m_column);
    }

    private bool OnGripAt(float x) => IsRightToLeft ? (x <= Grip) : (x >= Size.X - Grip);

    private bool OnGrip(Float2 world) => OnGripAt(ConvertToNodeSpace(world).X);
}

// A table row's content: one cell per column, placed by the table's widths.
public partial class TableRowContent : UIWidget
{
    /// The view whose row holds it.
    private readonly TableView m_table;

    private readonly List<Label> m_cells = [];

    public TableRowContent(TableView table)
    {
        ArgumentNullException.ThrowIfNull(table);

        m_table = table;
        Tag = "tablerowcontent";
    }

    public int CellCount => m_cells.Count;

    public Label? CellAt(int i) => ((i >= 0) && (i < m_cells.Count)) ? m_cells[i] : null;

    /// As many cells as `count`.
    public void EnsureCells(int count)
    {
        while (m_cells.Count < count)
        {
            // A row's cell, not a sheet's generic label.
            Label cell = new Label { Tag = "tablecell" };
            using (new Node.StyleWriteScope(cell))
            {
                cell.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
                cell.Padding = new Thickness(8.0f, 0.0f, 8.0f, 0.0f);

                // A press on it is the row's.
                cell.HitTestVisible = false;
            }

            ShareTextStyle(cell);
            AddChild(cell);
            m_cells.Add(cell);
        }

        for (int i = 0; i < m_cells.Count; i++)
        {
            m_cells[i].Displayed = i < count;
        }
    }

    public override Float2 MeasureContent(Float2 available)
    {
        // As tall as its tallest cell at its column's width.
        float height = 0.0f;
        for (int c = 0; c < m_cells.Count; c++)
        {
            if (m_cells[c].Displayed)
            {
                float w = m_table.GetColumnWidth(c);
                height = Diligent.Core.Math.Max(height, m_cells[c].Measure(
                    new LayoutConstraints
                    {
                        Min = new Float2(w, 0.0f),
                        Max = new Float2(w, LayoutConstraints.Unbounded),
                        PercentBase = new Float2(w, -1.0f),
                        ExactWidth = true,
                        ExactHeight = false,
                    }).Y);
            }
        }

        return new Float2(available.X, height);
    }

    public override void OnLayout()
    {
        // Its columns from the inline start.
        Rect box = ContentBounds;
        bool rtl = IsRightToLeft;
        float x = box.X;
        for (int c = 0; c < m_cells.Count; c++)
        {
            if (!m_cells[c].Displayed)
            {
                continue;
            }

            float w = m_table.GetColumnWidth(c);
            m_cells[c].Arrange(Rect.MirroredIn(new Rect(x, box.Y, w, box.Height), box, rtl));
            x += w;
        }
    }

    protected override void OnTextStyleChange()
    {
        foreach (Label cell in m_cells)
        {
            ShareTextStyle(cell);
        }
    }
}

/// A row of a table written in markup: its cells as text, `|` between them.
[GuiReflect(true)]
public partial class TableItem : UIWidget
{
    private string m_cells = string.Empty;
    private System.Action? m_onCellsChanged;

    public TableItem()
    {
        Tag = "tableitem";

        // Data, not drawn.
        Displayed = false;
    }

    /// Its cells, `|` between them. Set after the table took it in, the table's row follows.
    [GuiProperty]
    public string Cells
    {
        get => m_cells;
        set
        {
            m_cells = value;
            m_onCellsChanged?.Invoke();
        }
    }

    /// The table that took it in hears when its cells change.
    public void SetOnCellsChanged(System.Action? callback) => m_onCellsChanged = callback;

    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (!name.Equals("cells", StringComparison.Ordinal))
        {
            return base.SetMarkupAttribute(name, value);
        }

        m_cells = value.ToString();
        return true;
    }
}

[GuiReflect(true)]
public partial class TableView : ItemView
{
    private readonly UIWidget m_header;
    private readonly List<TableHeaderCell> m_headerCells = [];

    /// Auto when unset.
    private readonly List<LayoutLength> m_columnWidths = [];

    /// Resolved for the current layout; RowWidth works them out.
    private readonly List<float> m_widths = [];

    /// The items markup's rows came from, each its row's.
    private readonly List<TableItem> m_rowItems = [];

    private ColumnClickCallback? m_onHeaderClicked;
    private int m_sortColumn = -1;
    private SortOrder m_sortOrder = SortOrder.None;
    private float m_headerHeight = 26.0f;
    private float m_minColumnWidth = 40.0f;

    /// Markup's rows.
    private TableModel? m_ownTable;

    /// Over it, so its header sorts.
    private SortingProxyModel? m_ownProxy;

    /// Where markup's rows land, then are taken in.
    private Node? m_markupHost;

    private bool m_editable;
    private readonly Color m_headerColor = new Color(0.20f, 0.22f, 0.27f, 1.0f);
    private readonly Color m_headerTextColor = new Color(0.86f, 0.89f, 0.94f, 1.0f);

    public TableView()
    {
        Tag = "tableview";

        // What a screen reader takes it for.
        AccessRoleName = "table";

        m_header = new UIWidget { Tag = "tableheader" };

        // Its own face, which a sheet's replaces.
        m_header.SetBox(NodeBox.FilledBox(m_headerColor, new NodeBox()));
        AddChild(m_header);

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            TextColor = new Color(0.86f, 0.89f, 0.94f, 1.0f);

            // Columns past its width.
            EditLayoutStyle(s => s.OverflowX = Overflow.Auto);
        }
    }

    public float HeaderHeight
    {
        get => m_headerHeight;
        set
        {
            m_headerHeight = Diligent.Core.Math.Max(0.0f, value);
            RequestLayout();
        }
    }

    public Node Header => m_header;

    public int SortColumn => m_sortColumn;

    public SortOrder SortOrder => m_sortOrder;

    public int ColumnCount => (Model != null) ? Model.ColumnCount() : 0;

    /// The narrowest a column gets, whether squeezed or dragged.
    public float MinColumnWidth
    {
        get => m_minColumnWidth;
        set
        {
            m_minColumnWidth = Diligent.Core.Math.Max(1.0f, value);
            RequestLayout();
        }
    }

    /// Its columns' total width in the last layout, which may pass the view's: it scrolls across.
    public float ColumnsWidth
    {
        get
        {
            float total = 0.0f;
            foreach (float w in m_widths)
            {
                total += w;
            }

            return total;
        }
    }

    /// Every column's width as text, one per column, as markup's `column-widths` writes it; a
    /// bare number is pixels.
    [GuiProperty("column-widths")]
    public string ColumnWidthsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            for (int c = 0; c < m_columnWidths.Count; c++)
            {
                if (c > 0)
                {
                    text.Append(' ');
                }

                LayoutLength w = m_columnWidths[c];
                switch (w.Kind)
                {
                    case LayoutLengthKind.Px:
                        text.Append(CultureInfo.InvariantCulture, $"{w.Value}px");
                        break;
                    case LayoutLengthKind.Percent:
                        text.Append(CultureInfo.InvariantCulture, $"{w.Value}%");
                        break;
                    case LayoutLengthKind.Calc:
                        text.Append(CultureInfo.InvariantCulture,
                            $"calc({w.Value}px + {w.PercentPart}%)");
                        break;
                    default:
                        text.Append("auto");
                        break;
                }
            }

            return text.ToString();
        }

        set
        {
            m_columnWidths.Clear();
            ReadOnlySpan<char> rest = ParseUtil.Trim(value);
            while (rest.Length != 0)
            {
                int end = 0;
                while ((end < rest.Length) && (rest[end] != ' '))
                {
                    end++;
                }

                ReadOnlySpan<char> word = rest[..end];
                rest = ParseUtil.Trim(rest[end..]);

                LayoutLength width = new LayoutLength();
                if ((word.Length > 1) && (word[^1] == '%'))
                {
                    width = LayoutLength.Percent(ParseNumber(word[..^1]));
                }
                else if (!word.Equals("auto", StringComparison.Ordinal))
                {
                    ReadOnlySpan<char> digits =
                        ((word.Length > 2) && word[^2..].Equals("px", StringComparison.Ordinal))
                            ? word[..^2]
                            : word;
                    width = LayoutLength.Px(ParseNumber(digits));
                }

                m_columnWidths.Add(width);
            }

            RequestLayout();
        }
    }

    /// Its columns' names, `|` between them, as markup's `columns` writes it.
    [GuiProperty("columns")]
    public string ColumnsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            StringBuilder name = new StringBuilder();
            for (int c = 0; c < ColumnCount; c++)
            {
                if (c > 0)
                {
                    text.Append('|');
                }

                name.Clear();
                Model!.ColumnName(c, name);
                text.Append(name);
            }

            return text.ToString();
        }

        set
        {
            EnsureOwnModel();
            List<string> columns = [];
            ListBox.SplitItems(value, columns);
            m_ownTable!.SetColumns(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(columns));
        }
    }

    /// Its own model's cells may be edited in place, with F2.
    [GuiProperty("editable")]
    public bool Editable
    {
        get => m_editable;
        set
        {
            EnsureOwnModel();
            m_ownTable!.Editable = value;
            m_editable = value;
        }
    }

    /// Markup's children are its rows, TableItems.
    public override Node ChildHost => m_markupHost ??= new MarkupChildHost(AdoptRows);

    /// A column's width: pixels, a percentage of the view's width, or auto.
    public void SetColumnWidth(int column, LayoutLength width)
    {
        while (m_columnWidths.Count <= column)
        {
            m_columnWidths.Add(new LayoutLength());
        }

        m_columnWidths[column] = width;
        RequestLayout();
    }

    /// A column's width in the last layout.
    public float GetColumnWidth(int column) =>
        ((column >= 0) && (column < m_widths.Count)) ? m_widths[column] : 0.0f;

    /// The sort indicator: which column shows which way. A header click that sorts sets it.
    public void SetSortIndicator(int column, SortOrder order)
    {
        m_sortColumn = column;
        m_sortOrder = order;
        foreach (TableHeaderCell cell in m_headerCells)
        {
            cell.Invalidate();
        }
    }

    /// Header clicks, by column; with none set, a click sorts where the model can.
    public void SetOnColumnHeaderClicked(ColumnClickCallback? callback) =>
        m_onHeaderClicked = callback;

    protected override string RowTag => "tablerow";

    protected override float ContentTopInset => m_headerHeight;

    protected override void OnModelChanged() => SyncHeader();

    /// Its header cells write in its font; their colour is their own.
    protected override void OnTextStyleChange()
    {
        foreach (TableHeaderCell h in m_headerCells)
        {
            ShareTextStyle(h, false);
        }

        base.OnTextStyleChange();
    }

    /// The columns' widths for this layout, from the content box's width: a row is as wide as
    /// the view, or as the columns when they are wider.
    protected override float RowWidth(float width)
    {
        ComputeColumnWidths(width);
        return Diligent.Core.Math.Max(width, ColumnsWidth);
    }

    protected override Node CreateContent(uint type) => new TableRowContent(this);

    protected override void BindContent(Node content, int item, ModelIndex index)
    {
        ArgumentNullException.ThrowIfNull(content);

        TableRowContent row = (TableRowContent)content;
        int columns = ColumnCount;
        row.EnsureCells(columns);

        StringBuilder text = new StringBuilder();
        for (int c = 0; c < columns; c++)
        {
            text.Clear();
            Model!.Data(Model.Index(item, c)).AppendTo(text);
            row.CellAt(c)!.Text = text.ToString();
        }
    }

    protected override Rect EditRect(ItemRow row, int column)
    {
        ArgumentNullException.ThrowIfNull(row);

        Rect box = row.ContentBounds;
        float x = box.X;
        for (int c = 0; (c < column) && (c < m_widths.Count); c++)
        {
            x += m_widths[c];
        }

        return Rect.MirroredIn(
            new Rect(x, box.Y, GetColumnWidth(Diligent.Core.Math.Max(0, column)), box.Height),
            box, IsRightToLeft);
    }

    /// The header lies at the top of the view, over the rows scrolled under it. See the file
    /// comment.
    protected override void OnLayoutDecorations()
    {
        Rect box = ContentBounds;
        m_header.Visible = m_headerHeight > 0.0f;
        float width = Diligent.Core.Math.Max(box.Width, ColumnsWidth);
        m_header.Arrange(new Rect(RowLeft(box, width), box.Y + ScrollOffset.Y, width,
            m_headerHeight));

        Rect across = new Rect(0.0f, 0.0f, width, m_headerHeight);
        bool rtl = IsRightToLeft;
        float x = 0.0f;
        for (int c = 0; c < m_headerCells.Count; c++)
        {
            float w = GetColumnWidth(c);
            m_headerCells[c].Arrange(Rect.MirroredIn(
                new Rect(x, 0.0f, w, m_headerHeight), across, rtl));
            x += w;
        }

        if (GetChildIndex(m_header) + 1 != ChildCount)
        {
            // Drawn, and pressed, over the rows.
            m_header.ToFront();
        }
    }

    /// A drag of a header cell's edge: the column takes that many pixels.
    internal void ResizeColumn(int column, float width) =>
        SetColumnWidth(column, LayoutLength.Px(
            Diligent.Core.Math.Max(m_minColumnWidth, width)));

    internal void HeaderClicked(int column)
    {
        if (m_onHeaderClicked != null)
        {
            m_onHeaderClicked(column);
            return;
        }

        // Nothing listening: sort by it where the model can, a new column ascending and the same
        // one turning over.
        SortOrder order = ((m_sortColumn == column) && (m_sortOrder == SortOrder.Ascending))
            ? SortOrder.Descending
            : SortOrder.Ascending;
        if ((Model != null) && Model.Sort(column, order))
        {
            SetSortIndicator(column, order);
        }
    }

    /// Markup's rows taken in, each item kept. See the file comment.
    private void AdoptRows(Node host)
    {
        ArgumentNullException.ThrowIfNull(host);

        EnsureOwnModel();
        while (host.ChildCount != 0)
        {
            Node child = host.GetChildAt(0)!;
            host.RemoveChild(child);
            if (child is TableItem item)
            {
                int row = m_ownTable!.RowCount(default);
                List<Variant> cells = [];
                ParseCells(item.Cells, cells);
                m_ownTable.AddRow(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cells));
                item.SetOnCellsChanged(() =>
                {
                    List<Variant> parsed = [];
                    ParseCells(item.Cells, parsed);
                    for (int c = 0; c < parsed.Count; c++)
                    {
                        m_ownTable.SetCell(row, c, parsed[c]);
                    }
                });

                m_rowItems.Add(item);
            }
        }
    }

    /// The header's cells follow the columns. See the file comment on keeping them.
    private void SyncHeader()
    {
        int columns = ColumnCount;
        while (m_headerCells.Count > columns)
        {
            TableHeaderCell cell = m_headerCells[^1];
            m_headerCells.RemoveAt(m_headerCells.Count - 1);
            cell.RemoveFromParent();
        }

        while (m_headerCells.Count < columns)
        {
            TableHeaderCell cell = new TableHeaderCell(this)
            {
                Column = m_headerCells.Count,
            };
            ShareTextStyle(cell, false);
            using (new Node.StyleWriteScope(cell))
            {
                cell.TextColor = m_headerTextColor;
            }

            m_header.AddChild(cell);
            m_headerCells.Add(cell);
        }

        StringBuilder name = new StringBuilder();
        for (int c = 0; c < columns; c++)
        {
            name.Clear();
            Model!.ColumnName(c, name);
            m_headerCells[c].Text = name.ToString();
        }
    }

    /// Pixels and percentages as they say, auto columns an equal share of what is left, none
    /// narrower than the minimum. See the file comment.
    private void ComputeColumnWidths(float bodyWidth)
    {
        int columns = ColumnCount;
        List<float> before = [.. m_widths];
        m_widths.Clear();

        float given = 0.0f;
        int autoCount = 0;
        for (int c = 0; c < columns; c++)
        {
            LayoutLength w = (c < m_columnWidths.Count)
                ? m_columnWidths[c]
                : new LayoutLength();
            float? px = w.Resolve(bodyWidth);
            if (px.HasValue)
            {
                given += Diligent.Core.Math.Max(m_minColumnWidth, px.Value);
            }
            else
            {
                autoCount++;
            }
        }

        float share = (autoCount > 0) ? (bodyWidth - given) / autoCount : 0.0f;
        for (int c = 0; c < columns; c++)
        {
            LayoutLength w = (c < m_columnWidths.Count)
                ? m_columnWidths[c]
                : new LayoutLength();
            float? px = w.Resolve(bodyWidth);
            m_widths.Add(Diligent.Core.Math.Max(m_minColumnWidth, px ?? share));
        }

        // Widths changed with the row's own width the same. See the file comment.
        bool changed = before.Count != m_widths.Count;
        for (int c = 0; (c < m_widths.Count) && !changed; c++)
        {
            changed = before[c] != m_widths[c];
        }

        if (changed)
        {
            foreach (ItemRow row in LiveRows)
            {
                row.Content?.RequestLayout();
            }
        }
    }

    private void EnsureOwnModel()
    {
        if (m_ownTable != null)
        {
            return;
        }

        m_ownTable = new TableModel();
        m_ownProxy = new SortingProxyModel(m_ownTable);
        Model = m_ownProxy;
    }

    /// A row's cells from text, added to `outCells`. See the file comment on numbers.
    private static void ParseCells(ReadOnlySpan<char> text, List<Variant> outCells)
    {
        List<string> cells = [];
        ListBox.SplitItems(text, cells);
        foreach (string cell in cells)
        {
            bool integer = cell.Length != 0;
            for (int i = 0; i < cell.Length; i++)
            {
                integer = integer
                    && (((cell[i] >= '0') && (cell[i] <= '9'))
                        || ((i == 0) && (cell[i] == '-') && (cell.Length > 1)));
            }

            double? number = double.TryParse(cell, CultureInfo.InvariantCulture, out double v)
                ? v
                : null;

            if (integer)
            {
                outCells.Add(new Variant((long)(number ?? 0.0)));
            }
            else if (number.HasValue && (cell.Length != 0))
            {
                outCells.Add(new Variant(number.Value));
            }
            else
            {
                outCells.Add(new Variant(cell));
            }
        }
    }

    /// A number written in a width; 0 when it is none.
    private static float ParseNumber(ReadOnlySpan<char> text) =>
        double.TryParse(text, CultureInfo.InvariantCulture, out double value)
            ? (float)value
            : 0.0f;
}

/// Told which column's header was clicked.
public delegate void ColumnClickCallback(int column);
