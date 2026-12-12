using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.GUI;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// The physics block's collision groups as a grid (the old editor's matrix): a row per group and a
// column per group, the column headers the groups' numbers (each named in its tooltip), the rows
// the numbers and names, and a check box where row and column meet on and below the diagonal, so
// each pair has one: whether the two collide. A click is the pair's write through the groups'
// source (both ways, one undo step). The grid's row for it is the source's `matrix` (hinted
// "CollisionMatrix"), beside its `groups` list, whose rows give each group's name; it reads the
// masks from the list's rows.
public sealed class CollisionMatrixEditor : PropertyEditor
{
    public const string Hint = "CollisionMatrix";
    public const float Cell = 20.0f;
    public const float NameWidth = 120.0f;

    /// The groups, as last built.
    private readonly List<string> m_names = [];

    /// Its children's (each row's holds them), row by row, the lower triangle.
    private readonly List<CheckBox> m_boxes = [];

    /// Showing the masks, not the user's click.
    private bool m_binding;

    public CollisionMatrixEditor()
    {
        AddClass("collision-matrix");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.RowGap = 2.0f;
        });
    }

    /// A line per group under the headers, so its grid row is as tall as they are.
    public override bool IsMultiline => true;

    /// How many groups it shows.
    public int Count => m_names.Count;

    public static void Register(PropertyEditorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.RegisterHint(Hint, () => new CollisionMatrixEditor(), true);
    }

    /// The box for the pair (`row`, `column`), `column` &lt;= `row`; null: none. NAMED BoxAt where
    /// the Beef called it Box, which a GUI node already has.
    public CheckBox? BoxAt(int row, int column)
    {
        if ((column > row) || (row >= m_names.Count))
        {
            return null;
        }

        return m_boxes[(row * (row + 1) / 2) + column];
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        int count = (int)System.Math.Max(value.Value.AsInt, 0);
        List<string> names = [];
        for (int i = 0; i < count; i++)
        {
            names.Add(Read($"{i}.name", PropertyKind.String).Value.AsString);
        }

        bool same = names.Count == m_names.Count;
        for (int i = 0; same && (i < names.Count); i++)
        {
            same = names[i] == m_names[i];
        }

        if (!same)
        {
            Build(names);
        }

        // Each box as its pair is now (a row's mask, as the source keeps it both ways).
        m_binding = true;
        try
        {
            for (int row = 0; row < count; row++)
            {
                ulong mask = (ulong)Read($"{row}.collides", PropertyKind.Flags).Value.AsInt;
                for (int column = 0; column <= row; column++)
                {
                    CheckBox? box = BoxAt(row, column);
                    if (box == null)
                    {
                        continue;
                    }

                    bool on = (mask & (1UL << column)) != 0;
                    if (box.Checked != on)
                    {
                        box.Checked = on;
                    }

                    box.Enabled = !IsReadOnly;
                }
            }
        }
        finally
        {
            m_binding = false;
        }
    }

    private static void Sized(UIWidget widget, float width) =>
        widget.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Shrink = 0.0f;
        });

    // The groups list's path beside its own: "…/matrix" reads "…/groups.<i>.<row>".
    private string GroupPath(string rest)
    {
        string own = Path;
        int slash = own.LastIndexOf('/');
        string head = (slash >= 0) ? own[..(slash + 1)] : string.Empty;
        return $"{head}groups.{rest}";
    }

    private PropertyValue Read(string rest, PropertyKind kind) =>
        (Host != null) ? Host.ReadPropertyValue(GroupPath(rest), kind) : default;

    // The pair's write, through the row's `collides` (the source writes both ways).
    private void Write(int row, int column, bool collides)
    {
        if (m_binding || (Host == null) || IsReadOnly)
        {
            return;
        }

        string path = GroupPath($"{row}.collides");
        PropertyWrite write = new PropertyWrite(
            new Variant((long)(collides ? (1UL << column) : 0UL)), 1UL << column);
        Host.BeginPropertyEdit(path);
        Host.CommitPropertyEdit(path, write);
    }

    // A line of the grid, added.
    private UIWidget AddLine()
    {
        UIWidget line = new UIWidget();
        line.AddClass("collision-matrix-row");
        line.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.Height = LayoutLength.Px(Cell);
        });

        _ = AddChild(line);
        return line;
    }

    // The headers and a row a group, a box at each pair on and below the diagonal.
    private void Build(List<string> names)
    {
        while (ChildCount > 0)
        {
            RemoveChild(GetChildAt(ChildCount - 1));
        }

        m_boxes.Clear();
        m_names.Clear();
        m_names.AddRange(names);

        int count = m_names.Count;
        UIWidget header = AddLine();
        Label corner = new Label();
        Sized(corner, NameWidth);
        _ = header.AddChild(corner);
        for (int column = 0; column < count; column++)
        {
            Label number = new Label();
            number.AddClass("collision-matrix-column");
            number.Text = column.ToString(CultureInfo.InvariantCulture);

            // Over its boxes.
            number.SetTextAlignment(TextHAlign.Center, TextVAlign.Middle);
            number.Tooltip = m_names[column];
            Sized(number, Cell);
            _ = header.AddChild(number);
        }

        for (int r = 0; r < count; r++)
        {
            UIWidget line = AddLine();
            Label name = new Label();
            name.AddClass("collision-matrix-name");
            name.Text = $"{r} {m_names[r]}";
            name.SetTextAlignment(TextHAlign.Left, TextVAlign.Middle);
            Sized(name, NameWidth);
            _ = line.AddChild(name);
            for (int column = 0; column <= r; column++)
            {
                int row = r;
                int pair = column;
                CheckBox box = new CheckBox
                {
                    Tooltip = $"{m_names[r]} and {m_names[column]} collide",
                };

                box.SetOnToggled(on => Write(row, pair, on));
                Sized(box, Cell);
                _ = line.AddChild(box);
                m_boxes.Add(box);
            }
        }
    }
}
