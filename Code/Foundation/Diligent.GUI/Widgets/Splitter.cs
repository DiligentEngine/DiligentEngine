using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// Splitter: panes side by side (or one above another) with a handle between each two that resizes
// them. The one splitter: docking's splits and every other split are this widget.
//
// Its children are its panes, laid out along its axis by their weights. Each pane gets at least
// its minimum along the axis: its sheet's min-width (or min-height), else none. Not its content's:
// the user alone moves a handle, so a pane whose content grows (a tab shown with longer text)
// wraps or clips it where it stands rather than pushing its neighbours. When even the minimums do
// not fit, it gives them and clips what passes its end.
//
// A SplitterHandle sits between each two panes, kept in step as panes come and go (a pane added in
// markup or by a script gets its handle). A handle is a widget of its own: focusable, read as a
// separator whose value is where it stands, dragged by the pointer, moved by the arrow keys along
// the axis (Shift for longer steps; Home and End to its limits), and a double click gives the
// panes back the shares they were given. A resize moves the two panes either side of the handle
// alone; a pane that goes gives its share to its neighbours, the other panes keeping theirs.
//
// PANESTATE IS A CLASS, WHERE THE BEEF HAD A STRUCT. The Beef's list indexer gives back a
// reference, so `mPanes[i].Weight = w` writes into the list; C#'s gives a copy, and the same line
// would change nothing. A class says what the Beef's code meant.

/// Which way a Splitter's panes go.
public enum SplitterAxis : byte
{
    /// Side by side, from the inline start.
    Horizontal,

    /// One above another.
    Vertical,
}

/// The handle between two of a Splitter's panes.
[GuiReflect]
public partial class SplitterHandle : UIWidget
{
    /// How far an arrow key moves it, and with Shift.
    public const float Step = 8.0f;

    public const float LongStep = 48.0f;

    private float m_thickness = 6.0f;

    // Where along it the press took it, in its own space.
    private float m_grab;

    private bool m_dragging;

    public SplitterHandle()
    {
        Tag = "splitter-handle";

        // What a screen reader takes it for.
        AccessRoleName = "separator";

        TabFocusable = true;

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.Shrink = 0.0f);
        }
    }

    /// Where it stands, as a screen reader reads a separator: the share of the panes' room before
    /// it, 0 to 100.
    [GuiProperty("", GuiPropertyFlags.None, "value")]
    public double Value
    {
        get
        {
            Splitter? splitter = Splitter;
            if (splitter == null)
            {
                return 0.0;
            }

            float before = 0.0f;
            float all = 0.0f;
            IReadOnlyList<float> sizes = splitter.SizesInternal;
            for (int i = 0; i < sizes.Count; i++)
            {
                all += sizes[i];
                if (i <= Index)
                {
                    before += sizes[i];
                }
            }

            return (all > 0.0f) ? (100.0 * before / all) : 0.0;
        }

        set
        {
            Splitter? splitter = Splitter;
            if (splitter == null)
            {
                return;
            }

            float all = 0.0f;
            foreach (float size in splitter.SizesInternal)
            {
                all += size;
            }

            float position = (float)(System.Math.Clamp(value, 0.0, 100.0) / 100.0) * all;
            IReadOnlyList<float> thickness = splitter.ThicknessInternal;
            for (int i = 0; (i < Index) && (i < thickness.Count); i++)
            {
                position += thickness[i];
            }

            if (splitter.IsRightToLeft && Horizontal)
            {
                // Its value runs from the inline start.
                position = splitter.ContentBounds.Width - position - Size.X;
            }

            splitter.MoveHandleTo(Index, position);
        }
    }

    // A separator reports a value between a minimum and a maximum, and these two are what a screen
    // reader reads off THIS handle through reflection. Static properties are not reflected members,
    // so making them static to please the analyzer would take them out of the accessibility report.
#pragma warning disable CA1822

    [GuiProperty("", GuiPropertyFlags.None, "min")]
    public double Min => 0.0;

    [GuiProperty("", GuiPropertyFlags.None, "max")]
    public double Max => 100.0;

#pragma warning restore CA1822

    /// How thick it is along its splitter's axis, when its sheet does not size it.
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

    public Splitter? Splitter => Parent as Splitter;

    /// Its place among its splitter's handles.
    public int Index
    {
        get
        {
            Splitter? splitter = Splitter;
            if (splitter != null)
            {
                IReadOnlyList<SplitterHandle> handles = splitter.HandlesInternal;
                for (int i = 0; i < handles.Count; i++)
                {
                    if (ReferenceEquals(handles[i], this))
                    {
                        return i;
                    }
                }
            }

            return 0;
        }
    }

    private bool Horizontal
    {
        get
        {
            Splitter? splitter = Splitter;
            return (splitter == null) || (splitter.Axis == SplitterAxis.Horizontal);
        }
    }

    public override Float2 MeasureContent(Float2 available) =>
        Horizontal ? new Float2(m_thickness, 0.0f) : new Float2(0.0f, m_thickness);

    public override bool OwnsPressDrag(Float2 local) => true;

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount >= 2)
        {
            Splitter?.ResetWeights();
            return;
        }

        m_dragging = true;

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        m_grab = Horizontal ? local.X : local.Y;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Splitter? splitter = Splitter;
        if (!m_dragging || (splitter == null))
        {
            return;
        }

        // The pointer in the splitter's content box, less where along the handle it was taken.
        Rect area = splitter.ContentBounds;
        Float2 local = splitter.ConvertToNodeSpace(e.Position);
        float at = Horizontal ? (local.X - area.X) : (local.Y - area.Y);
        splitter.MoveHandleTo(Index, at - m_grab);
    }

    protected override void OnMouseUp(MouseEvent e) => m_dragging = false;

    protected override void OnPointerCancel(MouseEvent e) => m_dragging = false;

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Splitter? splitter = Splitter;
        if (splitter == null)
        {
            return;
        }

        float step = ((e.Modifiers & Events.KeyModShift) != 0) ? LongStep : Step;
        Rect area = splitter.ContentBounds;
        float here = Horizontal ? (Position.X - area.X) : (Position.Y - area.Y);
        float to = here;
        KeyCode key = (KeyCode)e.KeyCode;
        if ((Horizontal && (key == KeyCode.Left)) || (!Horizontal && (key == KeyCode.Up)))
        {
            to = here - step;
        }
        else if ((Horizontal && (key == KeyCode.Right)) || (!Horizontal && (key == KeyCode.Down)))
        {
            to = here + step;
        }
        else if (key == KeyCode.Home)
        {
            // The inline start.
            to = (splitter.IsRightToLeft && Horizontal) ? 1.0e9f : -1.0e9f;
        }
        else if (key == KeyCode.End)
        {
            to = (splitter.IsRightToLeft && Horizontal) ? -1.0e9f : 1.0e9f;
        }
        else
        {
            return;
        }

        e.Handled = true;
        splitter.MoveHandleTo(Index, to);
    }
}

[GuiReflect(true)]
public partial class Splitter : UIWidget
{
    private readonly List<PaneState> m_panes = [];
    private readonly List<SplitterHandle> m_handles = [];
    private readonly List<float> m_given = [];

    // Each pane's size along the axis, as last laid out.
    private readonly List<float> m_sizes = [];

    // And its minimum.
    private readonly List<float> m_minimums = [];

    // Each handle's.
    private readonly List<float> m_thickness = [];

    private SplitterAxis m_axis = SplitterAxis.Horizontal;
    private bool m_syncing;
    private System.Action? m_onResized;

    public Splitter()
    {
        Tag = "splitter";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                // What passes its end when the minimums do not fit.
                s.OverflowX = Overflow.Hidden;
                s.OverflowY = Overflow.Hidden;
            });
        }
    }

    public SplitterAxis Axis
    {
        get => m_axis;
        set
        {
            if (value == m_axis)
            {
                return;
            }

            m_axis = value;
            foreach (SplitterHandle handle in m_handles)
            {
                MarkAxis(handle);

                // Its thickness lies along the other axis now.
                handle.RequestLayout();
            }

            RequestLayout();
        }
    }

    /// Markup's and a sheet's `axis`: horizontal or vertical.
    [GuiProperty("axis")]
    public string AxisName
    {
        get => (m_axis == SplitterAxis.Vertical) ? "vertical" : "horizontal";
        set => Axis = string.Equals(value, "vertical", StringComparison.Ordinal)
            ? SplitterAxis.Vertical
            : SplitterAxis.Horizontal;
    }

    public int PaneCount => m_panes.Count;

    /// Markup's and a sheet's `weights`: the shares, separated by spaces (or commas).
    [GuiProperty("weights")]
    public string WeightsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < m_given.Count; i++)
            {
                if (i != 0)
                {
                    _ = text.Append(' ');
                }

                _ = text.Append(m_given[i].ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        set
        {
            ReadOnlySpan<char> v = value;
            List<float> weights = [];
            int start = 0;
            for (int i = 0; i <= v.Length; i++)
            {
                if ((i == v.Length) || (v[i] == ' ') || (v[i] == ','))
                {
                    if (i > start)
                    {
                        weights.Add(
                            (float)TextRunsDetail.ParseFloat(v[start..i]).GetValueOrDefault(1.0));
                    }

                    start = i + 1;
                }
            }

            SetWeights(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(weights));
        }
    }

    /// The panes' sizes along the axis as last laid out, in order.
    public ReadOnlySpan<float> PaneSizes =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_sizes);

    /// Its panes' sizes, for its handles to read where they stand. Internal because the Beef
    /// reached across with `[Friend]`.
    internal IReadOnlyList<float> SizesInternal => m_sizes;

    /// Its handles' thicknesses, the same way.
    internal IReadOnlyList<float> ThicknessInternal => m_thickness;

    /// Its handles, so one can find its own index.
    internal IReadOnlyList<SplitterHandle> HandlesInternal => m_handles;

    private bool Horizontal => m_axis == SplitterAxis.Horizontal;

    public Node? GetPane(int index) => (index < m_panes.Count) ? m_panes[index].Pane : null;

    public SplitterHandle? GetHandle(int index) =>
        (index < m_handles.Count) ? m_handles[index] : null;

    /// The panes' shares, in order (any scale: 1 2 1 gives the middle pane half). They are what a
    /// double click on a handle gives back; panes past them take an even share.
    public void SetWeights(ReadOnlySpan<float> weights)
    {
        m_given.Clear();
        foreach (float weight in weights)
        {
            m_given.Add(weight);
        }

        ResetWeights();
    }

    /// Each pane's share now, adding up to 1, appended to `outWeights`.
    public void GetWeights(List<float> outWeights)
    {
        ArgumentNullException.ThrowIfNull(outWeights);

        float sum = 0.0f;
        foreach (PaneState pane in m_panes)
        {
            sum += pane.Weight;
        }

        foreach (PaneState pane in m_panes)
        {
            outWeights.Add((sum > 0.0f) ? (pane.Weight / sum) : 0.0f);
        }
    }

    /// The given shares back (an even share where none was given).
    public void ResetWeights()
    {
        for (int i = 0; i < m_panes.Count; i++)
        {
            m_panes[i].Weight = ((i < m_given.Count) && (m_given[i] > 0.0f)) ? m_given[i] : 1.0f;
        }

        RequestLayout();
        Changed();
    }

    /// Moves handle `index` so it starts `position` along the axis in this splitter's content box
    /// (physical: from the left, or the top), as far as the two panes' minimums let it.
    public void MoveHandleTo(int index, float position)
    {
        float at = position;
        if (((index + 1) >= m_panes.Count) || ((index + 1) >= m_sizes.Count)
            || (m_minimums.Count != m_sizes.Count))
        {
            return;
        }

        // Where it starts now, from the inline start; the position taken there too.
        float start = 0.0f;
        for (int i = 0; i <= index; i++)
        {
            start += m_sizes[i] + ((i < index) ? m_thickness[i] : 0.0f);
        }

        if (Horizontal && IsRightToLeft)
        {
            at = ContentBounds.Width - at - m_thickness[index];
        }

        float a = m_sizes[index];
        float b = m_sizes[index + 1];
        float lowest = m_minimums[index];
        float highest = a + b - m_minimums[index + 1];
        if (highest < lowest)
        {
            // The two have no room to give each other.
            return;
        }

        float to = Diligent.Core.Math.Clamp(a + at - start, lowest, highest);
        if (to == a)
        {
            return;
        }

        // The two panes alone change, their shares keeping their sum.
        float both = m_panes[index].Weight + m_panes[index + 1].Weight;
        m_panes[index].Weight = both * to / (a + b);
        m_panes[index + 1].Weight = both - m_panes[index].Weight;
        m_sizes[index] = to;
        m_sizes[index + 1] = a + b - to;
        RequestLayout();
        Changed();
    }

    /// After a handle moved or the shares were reset (what a dock layout writes back).
    public void SetOnResized(System.Action? callback) => m_onResized = callback;

    public override Float2 MeasureContent(Float2 available)
    {
        Float2 size = new Float2(0.0f, 0.0f);
        for (int i = 0; i < ChildCount; i++)
        {
            Node? child = GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            Float2 measured = child.Measure(new LayoutConstraints());
            if (Horizontal)
            {
                size.X += measured.X;
                size.Y = Diligent.Core.Math.Max(size.Y, measured.Y);
            }
            else
            {
                size.Y += measured.Y;
                size.X = Diligent.Core.Math.Max(size.X, measured.X);
            }
        }

        return size;
    }

    public override void OnChildrenChanged() => SyncPanes();

    public override void OnLayout()
    {
        Rect area = ContentBounds;
        float main = Horizontal ? area.Width : area.Height;
        int count = m_panes.Count;
        m_thickness.Clear();
        float handles = 0.0f;
        foreach (SplitterHandle handle in m_handles)
        {
            float t = Along(handle.Measure(new LayoutConstraints()));
            m_thickness.Add(t);
            handles += t;
        }

        float room = Diligent.Core.Math.Max(0.0f, main - handles);
        m_minimums.Clear();
        float minimums = 0.0f;
        foreach (PaneState pane in m_panes)
        {
            float least = MinimumOf(pane.Pane);
            m_minimums.Add(least);
            minimums += least;
        }

        // Each pane's share of the room, then those below their minimums held at them and the rest
        // shared again among the others, until none is below; when the minimums alone pass the
        // room, each has its minimum and what passes the end is clipped.
        SetCount(m_sizes, count);
        if (minimums >= room)
        {
            for (int i = 0; i < count; i++)
            {
                m_sizes[i] = m_minimums[i];
            }
        }
        else
        {
            bool[] held = new bool[count];
            for (int round = 0; round <= count; round++)
            {
                float free = room;
                float weights = 0.0f;
                for (int i = 0; i < count; i++)
                {
                    if (held[i])
                    {
                        free -= m_minimums[i];
                    }
                    else
                    {
                        weights += m_panes[i].Weight;
                    }
                }

                bool more = false;
                for (int i = 0; i < count; i++)
                {
                    if (held[i])
                    {
                        m_sizes[i] = m_minimums[i];
                        continue;
                    }

                    m_sizes[i] = (weights > 0.0f)
                        ? (free * m_panes[i].Weight / weights)
                        : (free / count);

                    if (m_sizes[i] < m_minimums[i])
                    {
                        held[i] = true;
                        more = true;
                    }
                }

                if (!more)
                {
                    break;
                }
            }
        }

        // In order from the inline start (a horizontal splitter right to left runs from the right).
        bool mirrored = Horizontal && IsRightToLeft;
        float along = 0.0f;
        for (int i = 0; i < count; i++)
        {
            Place(m_panes[i].Pane, m_sizes[i], area, mirrored, ref along);
            if (i < m_handles.Count)
            {
                Place(m_handles[i], m_thickness[i], area, mirrored, ref along);
            }
        }

        foreach (SplitterHandle handle in m_handles)
        {
            // Its value moved.
            handle.MarkAccessDirty();
        }
    }

    private static void SetCount(List<float> list, int count)
    {
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < count)
        {
            list.Add(0.0f);
        }
    }

    private float Along(Float2 v) => Horizontal ? v.X : v.Y;

    private void MarkAxis(SplitterHandle handle)
    {
        handle.RemoveClass(Horizontal ? "vertical" : "horizontal");
        handle.AddClass(Horizontal ? "horizontal" : "vertical");
        handle.Cursor = Horizontal ? Cursor.EwResize : Cursor.NsResize;
    }

    // Arranges `node` `size` along the axis from `along`, which it moves on past it.
    private void Place(Node node, float size, Rect area, bool mirrored, ref float along)
    {
        Rect at;
        if (Horizontal)
        {
            float x = mirrored ? ((area.X + area.Width) - along - size) : (area.X + along);
            at = new Rect(x, area.Y, size, area.Height);
        }
        else
        {
            at = new Rect(area.X, area.Y + along, area.Width, size);
        }

        node.Arrange(at);
        along += size;
    }

    // A pane's least size along the axis: its sheet's minimum, else none.
    private float MinimumOf(Node pane)
    {
        LayoutStyle s = pane.LayoutStyle;
        Rect area = ContentBounds;
        float? given = (Horizontal ? s.MinWidth : s.MinHeight)
            .Resolve(Horizontal ? area.Width : area.Height);

        return given.HasValue ? Diligent.Core.Math.Max(0.0f, given.Value) : 0.0f;
    }

    // The panes found among the children again, a handle between each two, the children in that
    // order; a pane gone gives its share to its neighbours.
    private void SyncPanes()
    {
        if (m_syncing)
        {
            return;
        }

        m_syncing = true;

        // The panes, in the children's order.
        List<Node> found = [];
        for (int i = 0; i < ChildCount; i++)
        {
            Node? child = GetChildAt(i);
            if ((child != null) && (child is not SplitterHandle))
            {
                found.Add(child);
            }
        }

        // Shares: a pane that stays keeps its own; one that went gives its share to its neighbours
        // that stay, in proportion to theirs; a new one takes its given share, or the average of
        // the others'.
        List<PaneState> before = [.. m_panes];
        m_panes.Clear();
        for (int i = 0; i < before.Count; i++)
        {
            if (found.Contains(before[i].Pane))
            {
                continue;
            }

            int previous = -1;
            int next = -1;
            for (int j = i; j > 0; j--)
            {
                if (found.Contains(before[j - 1].Pane))
                {
                    previous = j - 1;
                    break;
                }
            }

            for (int j = i + 1; j < before.Count; j++)
            {
                if (found.Contains(before[j].Pane))
                {
                    next = j;
                    break;
                }
            }

            float gone = before[i].Weight;
            float both = ((previous >= 0) ? before[previous].Weight : 0.0f)
                + ((next >= 0) ? before[next].Weight : 0.0f);

            if (previous >= 0)
            {
                before[previous].Weight += (both > 0.0f)
                    ? (gone * before[previous].Weight / both)
                    : gone;
            }

            if (next >= 0)
            {
                before[next].Weight += (both > 0.0f)
                    ? (gone * before[next].Weight / both)
                    : ((previous >= 0) ? 0.0f : gone);
            }
        }

        float kept = 0.0f;
        int keptCount = 0;
        foreach (PaneState state in before)
        {
            if (found.Contains(state.Pane))
            {
                kept += state.Weight;
                keptCount++;
            }
        }

        for (int i = 0; i < found.Count; i++)
        {
            PaneState state = new PaneState(found[i], 0.0f);
            bool known = false;
            foreach (PaneState old in before)
            {
                if (ReferenceEquals(old.Pane, found[i]))
                {
                    state.Weight = old.Weight;
                    known = true;
                }
            }

            if (!known)
            {
                state.Weight = ((i < m_given.Count) && (m_given[i] > 0.0f))
                    ? m_given[i]
                    : ((keptCount > 0) ? (kept / keptCount) : 1.0f);
            }

            m_panes.Add(state);
        }

        // A handle between each two panes.
        int wanted = (m_panes.Count > 0) ? (m_panes.Count - 1) : 0;
        while (m_handles.Count > wanted)
        {
            SplitterHandle last = m_handles[^1];
            m_handles.RemoveAt(m_handles.Count - 1);
            last.RemoveFromParent();
        }

        while (m_handles.Count < wanted)
        {
            SplitterHandle handle = new SplitterHandle();
            MarkAxis(handle);
            m_handles.Add(handle);
        }

        // The children in order: a pane, a handle, a pane, and so on (focus and a screen reader go
        // so).
        int at = 0;
        for (int i = 0; i < m_panes.Count; i++)
        {
            for (int k = 0; k < 2; k++)
            {
                Node? node = (k == 0)
                    ? m_panes[i].Pane
                    : ((i < m_handles.Count) ? m_handles[i] : null);

                if (node == null)
                {
                    continue;
                }

                if (!ReferenceEquals(GetChildAt(at), node))
                {
                    if (ReferenceEquals(node.Parent, this))
                    {
                        node.RemoveFromParent();
                    }

                    _ = AddChildAt(node, at);
                }

                at++;
            }
        }

        m_syncing = false;
        RequestLayout();
    }

    private void Changed() => m_onResized?.Invoke();

    /// One pane and its share. A class: see the file comment.
    private sealed partial class PaneState
    {
        public PaneState(Node pane, float weight)
        {
            Pane = pane;
            Weight = weight;
        }

        /// One of its children.
        public Node Pane { get; }

        public float Weight { get; set; }
    }
}
