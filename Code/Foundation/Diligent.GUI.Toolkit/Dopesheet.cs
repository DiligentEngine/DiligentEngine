using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The dopesheet: a timeline source's channels as rows folded by their paths' segments (component,
// property, channel), a parent row showing the keys of every channel under it, on a shared TimeAxis
// (a curve view stands under it on the same axis). Mouse first:
//   - a click on a key selects it (a parent's selects every key under it at that time; Shift or
//     Ctrl adds or takes away), a drag from nothing selects by a box;
//   - a drag moves the selected keys in time (the pressed key on a frame with a frame rate, all
//     kept in the clip), previewed through the source and committed once, Escape giving it up; the
//     source's answer says where the keys went, so the selection follows them;
//   - Delete removes them; a double click on a channel's row inserts a key there (its value the
//     source's);
//   - a click on a row's name folds or opens it; the wheel over the names scrolls the rows, over
//     the keys zooms about the pointer; a middle drag pans;
//   - a channel that holds sections (a clip, a sound, a shot) shows them as bars on its row: a
//     click selects one (letting go of the keys), a drag on its body moves it and a drag on either
//     end trims it, its start or end on a frame and kept in the clip; previewed through the source
//     and committed once, Escape giving it up; Delete removes it, and a double click on the row's
//     empty space adds one there. A parent row summarizes keys only.
// Its names are at the inline start (the right, right to left); time runs left to right in either
// direction, as the ruler's does, so a ruler and a curve view beside it start at its keys.

/// A row of a dopesheet: a segment of the channels' paths. A class: it owns its text.
public sealed class DopesheetRow
{
    /// The path to it ("Lamp.color").
    public string Path { get; set; } = string.Empty;

    /// Its last segment ("color").
    public string Name { get; set; } = string.Empty;

    /// Its segments less one.
    public uint Depth { get; set; }

    /// The channel it is; -1: only a parent.
    public int Channel { get; set; } = -1;

    public bool HasChildren { get; set; }

    public bool Folded { get; set; }
}

[GuiReflect(true)]
public partial class Dopesheet : UIWidget, ITimeAxisClient, ITimelineSourceClient
{
    public const float RowHeight = 20.0f;
    public const float Indent = 12.0f;
    public const float HitRadius = 5.0f;
    public const float DragThreshold = 3.0f;

    /// How near an end of a bar a press trims it.
    public const float SectionEdge = 5.0f;

    private readonly List<string> m_folded = [];
    private readonly List<TimelineKeyRef> m_selection = [];
    private readonly List<RowNode> m_nodes = [];
    private readonly List<int> m_roots = [];
    private readonly List<DopesheetRow> m_visible = [];

    // Each shown row's node.
    private readonly List<int> m_visibleNodes = [];

    // The keys under the press.
    private readonly List<TimelineKeyRef> m_pressed = [];

    // The selection as it was when the move began.
    private readonly List<TimelineKeyRef> m_moving = [];

    // Each name in turn.
    private readonly Text m_text = new();

    private TimeAxis? m_axis;

    // Not owned: the source outlives the view or is set to null first.
    private ITimelineSource? m_source;
    private float m_labelWidth = 160.0f;
    private float m_rowScroll;
    private bool m_dirty = true;
    private Drag m_drag = Drag.None;
    private Float2 m_pressAt;
    private Float2 m_boxTo;
    private bool m_additive;

    // The pressed key's time at the press.
    private float m_anchorTime;

    // Their earliest and latest times then.
    private float m_movingLow;
    private float m_movingHigh;
    private float m_panScroll;

    // The section selected, when m_hasSection.
    private bool m_hasSection;
    private TimelineSectionRef m_section;

    // The pressed section as it was at the press.
    private float m_sectionFromStart;
    private float m_sectionFromLength;

    // Which part of it was pressed: -1 its start, 1 its end, 0 its body.
    private int m_sectionPart;

    public Dopesheet()
    {
        Tag = "dopesheet";
        TabFocusable = true;
    }

    private enum Drag : byte
    {
        None,
        Pending,
        Keys,
        Box,
        Pan,

        /// Pressed on a section, not yet moved far enough to drag.
        SectionPending,

        SectionMove,

        /// Trimming its start.
        SectionStart,

        SectionEnd,
    }

    /// The axis it reads its time from.
    public TimeAxis? TimeAxis
    {
        get => m_axis;
        set
        {
            m_axis?.Leave(this);
            m_axis = value;
            m_axis?.Join(this);
            Invalidate();
        }
    }

    /// The channels it shows (not owned: the source outlives the view or is set to null first).
    public ITimelineSource? Source
    {
        get => m_source;
        set
        {
            m_source?.RemoveTimelineClient(this);
            m_source = value;
            m_source?.AddTimelineClient(this);
            m_selection.Clear();
            m_dirty = true;
            Invalidate();
        }
    }

    /// The names' column (pixels): a ruler above it starts this far in to line up.
    [GuiProperty("label-width")]
    public float LabelWidth
    {
        get => m_labelWidth;
        set
        {
            m_labelWidth = CoreMath.Max(value, 0.0f);
            Invalidate();
        }
    }

    /// The rows shown, folded ones' children left out.
    public List<DopesheetRow> Rows
    {
        get
        {
            Rebuild();
            return m_visible;
        }
    }

    /// The names' column and the keys' area (its own space).
    public Rect NamesBounds
    {
        get
        {
            Rect box = ContentBounds;
            float width = CoreMath.Min(m_labelWidth, box.Width);
            return new Rect(
                IsRightToLeft ? (box.Right - width) : box.X, box.Y, width, box.Height);
        }
    }

    public float KeysLeft
    {
        get
        {
            Rect box = ContentBounds;
            return IsRightToLeft ? box.X : (box.X + m_labelWidth);
        }
    }

    public float RowScroll => m_rowScroll;

    public IReadOnlyList<TimelineKeyRef> Selection => m_selection;

    /// Whether a section (a bar) is selected; a section and keys are never selected together.
    public bool HasSelectedSection => m_hasSection;

    public TimelineSectionRef SelectedSection => m_section;

    public override Cursor CursorNow => (m_drag == Drag.Pan) ? Cursor.Grabbing : base.CursorNow;

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("labels");
        outParts.Add("separator");
        outParts.Add("key");
        outParts.Add("summary");
        outParts.Add("selected");
        outParts.Add("playhead");
        outParts.Add("selection-box");
        outParts.Add("section");
        outParts.Add("section-selected");
    }

    public int FindRow(ReadOnlySpan<char> path)
    {
        Rebuild();
        for (int i = 0; i < m_visible.Count; i++)
        {
            if (path.Equals(m_visible[i].Path, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public void SetFolded(ReadOnlySpan<char> path, bool folded)
    {
        for (int i = 0; i < m_folded.Count; i++)
        {
            if (path.Equals(m_folded[i], StringComparison.Ordinal))
            {
                if (!folded)
                {
                    m_folded.RemoveAt(i);
                }

                m_dirty = true;
                Invalidate();
                return;
            }
        }

        if (folded)
        {
            m_folded.Add(new string(path));
        }

        m_dirty = true;
        Invalidate();
    }

    public bool IsFolded(ReadOnlySpan<char> path)
    {
        foreach (string at in m_folded)
        {
            if (path.Equals(at, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// The keys a row shows at each of its times: its channel's and every channel's under it.
    /// `times` and `keys` are emptied first.
    public void GetRowKeys(int row, List<float> times, List<List<TimelineKeyRef>> keys)
    {
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(keys);

        times.Clear();
        keys.Clear();
        Rebuild();
        if ((m_source == null) || (row < 0) || (row >= m_visibleNodes.Count))
        {
            return;
        }

        List<int> channels = [];
        Gather(m_visibleNodes[row], channels);
        List<float> channelTimes = [];
        foreach (int channel in channels)
        {
            // Its sections are drawn as bars on its own row.
            if (m_source.IsSectionChannel(channel))
            {
                continue;
            }

            m_source.GetKeyTimes(channel, channelTimes);
            for (int i = 0; i < channelTimes.Count; i++)
            {
                float t = channelTimes[i];
                int at = 0;
                while ((at < times.Count) && (times[at] < (t - 1e-5f)))
                {
                    at++;
                }

                if ((at < times.Count) && (CoreMath.Abs(times[at] - t) <= 1e-5f))
                {
                    keys[at].Add(new TimelineKeyRef(channel, i));
                    continue;
                }

                times.Insert(at, t);
                List<TimelineKeyRef> here = [new TimelineKeyRef(channel, i)];
                keys.Insert(at, here);
            }
        }
    }

    /// Where a row's key at `time` is drawn (its own space).
    public Float2 KeyPoint(int row, float time)
    {
        Rect box = ContentBounds;
        return new Float2(
            KeysLeft + ((m_axis != null) ? m_axis.TimeToOffset(time) : 0.0f),
            box.Y + (((float)row + 0.5f) * RowHeight) - m_rowScroll);
    }

    public int RowAtY(float y)
    {
        Rect box = ContentBounds;
        float at = y - box.Y + m_rowScroll;
        if (at < 0.0f)
        {
            return -1;
        }

        int row = (int)(at / RowHeight);
        return (row < Rows.Count) ? row : -1;
    }

    public float TimeAtX(float x) =>
        (m_axis != null) ? m_axis.OffsetToTime(x - KeysLeft) : 0.0f;

    public void SetSelection(ReadOnlySpan<TimelineKeyRef> keys)
    {
        m_selection.Clear();
        foreach (TimelineKeyRef key in keys)
        {
            Select(key, true);
        }

        Invalidate();
    }

    public bool IsSelected(TimelineKeyRef key)
    {
        foreach (TimelineKeyRef at in m_selection)
        {
            if (at == key)
            {
                return true;
            }
        }

        return false;
    }

    /// Deletes the selected keys, one change; false when none were.
    public bool DeleteSelected()
    {
        if ((m_source == null) || (m_selection.Count == 0))
        {
            return false;
        }

        bool done = m_source.DeleteKeys(CollectionsMarshal.AsSpan(m_selection));
        m_selection.Clear();
        Invalidate();
        return done;
    }

    public void SelectSection(TimelineSectionRef section)
    {
        m_hasSection = true;
        m_section = section;
        m_selection.Clear();
        Invalidate();
    }

    public void ClearSelectedSection()
    {
        m_hasSection = false;
        Invalidate();
    }

    /// Deletes the selected section, one change; false when none is selected.
    public bool DeleteSelectedSection()
    {
        if ((m_source == null) || !m_hasSection)
        {
            return false;
        }

        bool done = m_source.DeleteSection(m_section);
        m_hasSection = false;
        Invalidate();
        return done;
    }

    /// Where a section's bar is drawn on a row (its own space).
    public Rect SectionBar(int row, float start, float length)
    {
        float left = KeysLeft + ((m_axis != null) ? m_axis.TimeToOffset(start) : 0.0f);
        float right = KeysLeft
            + ((m_axis != null) ? m_axis.TimeToOffset(start + length) : 0.0f);
        float top = ContentBounds.Y + ((float)row * RowHeight) - m_rowScroll;
        return new Rect(
            left, top + 2.0f, CoreMath.Max(right - left, 2.0f), RowHeight - 4.0f);
    }

    public void OnTimeAxisChanged() => Invalidate();

    public void OnTimelineChanged()
    {
        m_dirty = true;
        if ((m_source != null) && m_hasSection && !IsSectionDrag(m_drag))
        {
            // An undo may take the section away.
            List<TimelineSection> sections = [];
            if (m_section.Channel < m_source.ChannelCount)
            {
                m_source.GetSections(m_section.Channel, sections);
            }

            if (m_section.Index >= sections.Count)
            {
                m_hasSection = false;
            }
        }

        if ((m_source != null) && (m_drag != Drag.Keys))
        {
            List<float> times = [];

            // An undo may take keys away.
            for (int i = m_selection.Count - 1; i >= 0; i--)
            {
                times.Clear();
                if (m_selection[i].Channel < m_source.ChannelCount)
                {
                    m_source.GetKeyTimes(m_selection[i].Channel, times);
                }

                if (m_selection[i].Index >= times.Count)
                {
                    m_selection.RemoveAt(i);
                }
            }
        }

        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect box = ContentBounds;
        Color labels = PartColor("labels", new Color(0.0f, 0.0f, 0.0f, 0.15f));
        Color separator = PartColor("separator", new Color(1.0f, 1.0f, 1.0f, 0.06f));
        Color keyColor = PartColor("key", new Color(0.8f, 0.8f, 0.85f, 1.0f));
        Color summary = PartColor("summary", new Color(0.55f, 0.58f, 0.65f, 1.0f));
        Color selected = PartColor("selected", new Color(1.0f, 0.8f, 0.3f, 1.0f));
        Color sectionColor = PartColor("section", new Color(0.36f, 0.45f, 0.62f, 0.9f));
        Color sectionSelected = PartColor(
            "section-selected", new Color(0.85f, 0.65f, 0.25f, 0.95f));
        ctx.PushClip(box);
        Rect names = NamesBounds;
        bool rtl = IsRightToLeft;
        Rect keysArea = new Rect(
            KeysLeft, box.Y, CoreMath.Max(0.0f, box.Width - names.Width), box.Height);
        ctx.VG.FillRect(names.ToRectangle(), labels);
        List<DopesheetRow> rows = Rows;
        List<float> times = [];
        List<List<TimelineKeyRef>> keys = [];
        for (int r = 0; r < rows.Count; r++)
        {
            DopesheetRow row = rows[r];
            float top = box.Y + ((float)r * RowHeight) - m_rowScroll;
            if ((top > box.Bottom) || ((top + RowHeight) < box.Y))
            {
                continue;
            }

            ctx.VG.FillRect(
                new Rectangle(box.X, top + RowHeight - 1.0f, box.Width, 1.0f), separator);

            // From the names' inline start: a chevron, then the name.
            float indent = 4.0f + ((float)row.Depth * Indent);
            float side = rtl ? -1.0f : 1.0f;
            float start = rtl ? (names.Right - indent) : (names.X + indent);
            if (row.HasChildren)
            {
                // A chevron: toward the inline end when folded, down when open.
                PathBuilder chevron = new PathBuilder();
                float cx = start + (side * 4.0f);
                float cy = top + (RowHeight * 0.5f);
                if (row.Folded)
                {
                    chevron.MoveTo(cx - (side * 2.0f), cy - 4.0f);
                    chevron.LineTo(cx + (side * 3.0f), cy);
                    chevron.LineTo(cx - (side * 2.0f), cy + 4.0f);
                }
                else
                {
                    chevron.MoveTo(cx - 4.0f, cy - 2.0f);
                    chevron.LineTo(cx, cy + 3.0f);
                    chevron.LineTo(cx + 4.0f, cy - 2.0f);
                }

                chevron.Close();
                ctx.VG.FillPath(chevron.ToPath(), TextColor);
            }

            if (m_text.HasFont)
            {
                ctx.PushClip(
                    new Rect(
                        names.X + 2.0f,
                        top,
                        CoreMath.Max(0.0f, names.Width - 4.0f),
                        RowHeight));
                m_text.SetString(row.Name);
                float width = m_text.Measure().X;
                m_text.Draw(
                    ctx,
                    new Float2(
                        rtl ? (start - 12.0f - width) : (start + 12.0f), top + 3.0f));
                ctx.PopClip();
            }

            if (m_axis == null)
            {
                continue;
            }

            ctx.PushClip(new Rect(keysArea.X, top, keysArea.Width, RowHeight));
            if ((row.Channel >= 0) && (m_source != null)
                && m_source.IsSectionChannel(row.Channel))
            {
                List<TimelineSection> sections = [];
                m_source.GetSections(row.Channel, sections);
                for (int i = 0; i < sections.Count; i++)
                {
                    Rect bar = SectionBar(r, sections[i].Start, sections[i].Length);
                    bool chosen = m_hasSection && (m_section.Channel == row.Channel)
                        && (m_section.Index == i);
                    ctx.VG.FillRect(
                        bar.ToRectangle(), chosen ? sectionSelected : sectionColor);
                    if (m_text.HasFont && (sections[i].Label.Length != 0)
                        && (bar.Width > 12.0f))
                    {
                        ctx.PushClip(
                            new Rect(
                                bar.X + 3.0f,
                                bar.Y,
                                CoreMath.Max(0.0f, bar.Width - 6.0f),
                                bar.Height));
                        m_text.SetString(sections[i].Label);
                        m_text.Draw(ctx, new Float2(bar.X + 4.0f, top + 3.0f));
                        ctx.PopClip();
                    }
                }

                ctx.PopClip();
                continue;
            }

            GetRowKeys(r, times, keys);
            for (int i = 0; i < times.Count; i++)
            {
                Float2 at = KeyPoint(r, times[i]);
                bool on = AllSelected(CollectionsMarshal.AsSpan(keys[i]));
                float size = (row.Channel >= 0) ? 5.0f : 4.0f;
                PathBuilder diamond = new PathBuilder();
                diamond.MoveTo(at.X, at.Y - size);
                diamond.LineTo(at.X + size, at.Y);
                diamond.LineTo(at.X, at.Y + size);
                diamond.LineTo(at.X - size, at.Y);
                diamond.Close();
                ctx.VG.FillPath(
                    diamond.ToPath(),
                    on ? selected : ((row.Channel >= 0) ? keyColor : summary));
            }

            ctx.PopClip();
        }

        if (m_axis != null)
        {
            Color playhead = PartColor("playhead", new Color(0.31f, 0.61f, 1.0f, 1.0f));
            float x = KeysLeft + m_axis.TimeToOffset(m_axis.Playhead);
            if ((x >= keysArea.X) && (x <= keysArea.Right))
            {
                ctx.VG.FillRect(
                    new Rectangle(CoreMath.Floor(x), box.Y, 1.0f, box.Height), playhead);
            }
        }

        if (m_drag == Drag.Box)
        {
            Color fill = PartColor("selection-box", new Color(0.31f, 0.61f, 1.0f, 0.2f));
            ctx.VG.FillRect(
                new Rectangle(
                    CoreMath.Min(m_pressAt.X, m_boxTo.X),
                    CoreMath.Min(m_pressAt.Y, m_boxTo.Y),
                    CoreMath.Abs(m_boxTo.X - m_pressAt.X),
                    CoreMath.Abs(m_boxTo.Y - m_pressAt.Y)),
                fill);
        }

        ctx.PopClip();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_source == null) || (m_axis == null))
        {
            return;
        }

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            m_drag = Drag.Pan;
            m_pressAt = local;
            m_panScroll = m_axis.Scroll;
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        RequestFocus();
        if (NamesBounds.Contains(local))
        {
            // The names: a click folds or opens a row that has children.
            int row = RowAtY(local.Y);
            if ((row >= 0) && Rows[row].HasChildren)
            {
                SetFolded(Rows[row].Path, !Rows[row].Folded);
            }

            return;
        }

        m_pressAt = local;
        m_boxTo = local;
        m_additive = (e.Modifiers & (Events.KeyModShift | Events.KeyModCtrl)) != 0;

        // A section's bar: select it, and a drag moves or trims it.
        if (SectionAt(
            local,
            out TimelineSectionRef pressed,
            out m_sectionFromStart,
            out m_sectionFromLength,
            out m_sectionPart))
        {
            m_selection.Clear();
            m_hasSection = true;
            m_section = pressed;
            m_drag = Drag.SectionPending;
            m_pressed.Clear();
            Invalidate();
            return;
        }

        m_hasSection = false;
        bool onKey = KeysAt(local, m_pressed, out float time);
        if ((e.ClickCount == 2) && !onKey)
        {
            int row = RowAtY(local.Y);
            int channel = (row >= 0) ? Rows[row].Channel : -1;
            if ((channel >= 0) && m_source.IsSectionChannel(channel))
            {
                float at = CoreMath.Clamp(
                    m_axis.Snap(TimeAtX(local.X)), 0.0f, m_axis.Duration);
                if (m_source.InsertSection(channel, at, out TimelineSectionRef made))
                {
                    m_selection.Clear();
                    m_hasSection = true;
                    m_section = made;
                }
            }
            else if (channel >= 0)
            {
                float at = CoreMath.Clamp(
                    m_axis.Snap(TimeAtX(local.X)), 0.0f, m_axis.Duration);
                if (m_source.InsertKey(channel, at, out TimelineKeyRef made))
                {
                    m_selection.Clear();
                    m_selection.Add(made);
                }
            }

            m_drag = Drag.None;
            Invalidate();
            return;
        }

        if (onKey)
        {
            m_anchorTime = time;
            bool all = AllSelected(CollectionsMarshal.AsSpan(m_pressed));
            if (m_additive)
            {
                foreach (TimelineKeyRef key in m_pressed)
                {
                    Select(key, !all);
                }
            }
            else if (!all)
            {
                m_selection.Clear();
                foreach (TimelineKeyRef key in m_pressed)
                {
                    m_selection.Add(key);
                }
            }

            m_drag = AllSelected(CollectionsMarshal.AsSpan(m_pressed))
                ? Drag.Pending
                : Drag.None;
        }
        else
        {
            if (!m_additive)
            {
                m_selection.Clear();
            }

            m_drag = Drag.Box;
        }

        Invalidate();
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_drag == Drag.None) || (m_source == null) || (m_axis == null))
        {
            return;
        }

        Float2 local = ConvertToNodeSpace(e.Position);
        switch (m_drag)
        {
            case Drag.SectionPending:
                if (CoreMath.Abs(local.X - m_pressAt.X) < DragThreshold)
                {
                    return;
                }

                m_drag = (m_sectionPart < 0)
                    ? Drag.SectionStart
                    : ((m_sectionPart > 0) ? Drag.SectionEnd : Drag.SectionMove);
                m_source.BeginSectionEdit();
                EditSectionTo(local.X);
                break;

            case Drag.SectionMove:
            case Drag.SectionStart:
            case Drag.SectionEnd:
                EditSectionTo(local.X);
                break;

            case Drag.Pending:
                {
                    if ((CoreMath.Abs(local.X - m_pressAt.X) < DragThreshold)
                        && (CoreMath.Abs(local.Y - m_pressAt.Y) < DragThreshold))
                    {
                        return;
                    }

                    m_drag = Drag.Keys;
                    m_moving.Clear();
                    List<float> times = [];
                    bool first = true;
                    foreach (TimelineKeyRef key in m_selection)
                    {
                        m_moving.Add(key);
                        m_source.GetKeyTimes(key.Channel, times);
                        if (key.Index >= times.Count)
                        {
                            continue;
                        }

                        m_movingLow = first
                            ? times[key.Index]
                            : CoreMath.Min(m_movingLow, times[key.Index]);
                        m_movingHigh = first
                            ? times[key.Index]
                            : CoreMath.Max(m_movingHigh, times[key.Index]);
                        first = false;
                    }

                    m_source.BeginKeysMove();
                    MoveTo(local.X);
                    break;
                }

            case Drag.Keys:
                MoveTo(local.X);
                break;

            case Drag.Box:
                m_boxTo = local;
                Invalidate();
                break;

            case Drag.Pan:
                m_axis.Scroll =
                    m_panScroll - ((local.X - m_pressAt.X) / m_axis.PixelsPerSecond);
                break;

            default:
                break;
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_drag == Drag.Pan)
        {
            if (e.Button == MouseButton.Middle)
            {
                m_drag = Drag.None;
            }

            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        if (m_drag == Drag.SectionPending)
        {
            // A click: the section stays selected.
            m_drag = Drag.None;
            return;
        }

        if ((m_drag == Drag.Box) && (m_source != null))
        {
            Float2 to = ConvertToNodeSpace(e.Position);
            float left = CoreMath.Min(m_pressAt.X, to.X);
            float right = CoreMath.Max(m_pressAt.X, to.X);
            float top = CoreMath.Min(m_pressAt.Y, to.Y);
            float bottom = CoreMath.Max(m_pressAt.Y, to.Y);
            List<float> times = [];
            List<List<TimelineKeyRef>> keys = [];
            for (int row = 0; row < Rows.Count; row++)
            {
                GetRowKeys(row, times, keys);
                for (int i = 0; i < times.Count; i++)
                {
                    Float2 at = KeyPoint(row, times[i]);
                    if ((at.X >= left) && (at.X <= right) && (at.Y >= top)
                        && (at.Y <= bottom))
                    {
                        foreach (TimelineKeyRef key in keys[i])
                        {
                            Select(key, true);
                        }
                    }
                }
            }

            m_drag = Drag.None;
            Invalidate();
            return;
        }

        if ((m_drag == Drag.Pending) && !m_additive)
        {
            // A click on a key of several selected selects it alone.
            m_selection.Clear();
            foreach (TimelineKeyRef key in m_pressed)
            {
                m_selection.Add(key);
            }

            Invalidate();
        }

        EndDrag(true);
    }

    protected override void OnPointerCancel(MouseEvent e) => EndDrag(false);

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Escape)
            && ((m_drag == Drag.Keys) || IsSectionDrag(m_drag)))
        {
            e.Handled = true;
            EndDrag(false);
            return;
        }

        if ((e.Modifiers == 0) && ((key == KeyCode.Delete) || (key == KeyCode.Backspace))
            && (m_drag == Drag.None))
        {
            e.Handled = m_hasSection ? DeleteSelectedSection() : DeleteSelected();
        }
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        float steps = (e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X;
        if (steps == 0.0f)
        {
            return;
        }

        e.Handled = true;
        Float2 local = ConvertToNodeSpace(e.Position);
        Rect box = ContentBounds;
        if (NamesBounds.Contains(local))
        {
            // Over the names: the rows scroll, kept in what they fill.
            float most = CoreMath.Max(
                0.0f, ((float)Rows.Count * RowHeight) - box.Height);
            m_rowScroll = CoreMath.Clamp(
                m_rowScroll - (steps * RowHeight * 3.0f), 0.0f, most);
            Invalidate();
            return;
        }

        m_axis?.ZoomAbout(TimeAtX(local.X), CoreMath.Pow(1.2f, steps));
    }

    protected override void OnTextStyleChange()
    {
        m_text.Font = Font;
        m_text.SetFontSelection(
            FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
        m_text.Color = TextColor;
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Top);
    }

    private static bool IsSectionDrag(Drag drag) =>
        (drag == Drag.SectionMove) || (drag == Drag.SectionStart)
            || (drag == Drag.SectionEnd);

    private Color PartColor(string name, Color fallback)
    {
        PartStyle part = GetPartStyle(name);
        Color color = part.HasBackground ? part.Box.BackgroundColor : fallback;
        color.A *= part.Opacity;
        return color;
    }

    // The rows again from the channels' paths: a tree by segments, in the order they first appear,
    // then the shown rows in order (a folded row's children left out).
    private void Rebuild()
    {
        if (!m_dirty)
        {
            return;
        }

        m_dirty = false;
        m_nodes.Clear();
        m_roots.Clear();
        m_visible.Clear();
        m_visibleNodes.Clear();
        if (m_source == null)
        {
            return;
        }

        for (int c = 0; c < m_source.ChannelCount; c++)
        {
            string path = m_source.GetChannelPath(c);
            int parent = -1;
            int start = 0;
            uint depth = 0;
            while (start <= path.Length)
            {
                int end = start;
                while ((end < path.Length) && (path[end] != '.'))
                {
                    end++;
                }

                string prefix = path[..end];
                string name = path[start..end];
                List<int> siblings = (parent < 0) ? m_roots : m_nodes[parent].Children;
                int found = -1;
                foreach (int n in siblings)
                {
                    if (string.Equals(m_nodes[n].Path, prefix, StringComparison.Ordinal))
                    {
                        found = n;
                    }
                }

                if (found < 0)
                {
                    m_nodes.Add(new RowNode
                    {
                        Path = prefix,
                        Name = name,
                        Depth = depth,
                    });

                    found = m_nodes.Count - 1;
                    if (parent < 0)
                    {
                        m_roots.Add(found);
                    }
                    else
                    {
                        m_nodes[parent].Children.Add(found);
                    }
                }

                parent = found;
                depth++;
                if (end >= path.Length)
                {
                    break;
                }

                start = end + 1;
            }

            if (parent >= 0)
            {
                m_nodes[parent].Channel = c;
            }
        }

        foreach (int root in m_roots)
        {
            Show(root);
        }
    }

    private void Show(int node)
    {
        RowNode n = m_nodes[node];
        DopesheetRow row = new DopesheetRow
        {
            Path = n.Path,
            Name = n.Name,
            Depth = n.Depth,
            Channel = n.Channel,
            HasChildren = n.Children.Count != 0,
        };

        row.Folded = row.HasChildren && IsFolded(n.Path);
        bool folded = row.Folded;
        m_visible.Add(row);
        m_visibleNodes.Add(node);
        if (!folded)
        {
            foreach (int child in n.Children)
            {
                Show(child);
            }
        }
    }

    private void Gather(int node, List<int> channels)
    {
        if (m_nodes[node].Channel >= 0)
        {
            channels.Add(m_nodes[node].Channel);
        }

        foreach (int child in m_nodes[node].Children)
        {
            Gather(child, channels);
        }
    }

    private void Select(TimelineKeyRef key, bool on)
    {
        for (int i = 0; i < m_selection.Count; i++)
        {
            if (m_selection[i] == key)
            {
                if (!on)
                {
                    m_selection.RemoveAt(i);
                }

                return;
            }
        }

        if (on)
        {
            m_selection.Add(key);
        }
    }

    private bool AllSelected(ReadOnlySpan<TimelineKeyRef> keys)
    {
        foreach (TimelineKeyRef key in keys)
        {
            if (!IsSelected(key))
            {
                return false;
            }
        }

        return !keys.IsEmpty;
    }

    // The keys under a point of the key area: a row's marker within reach.
    private bool KeysAt(Float2 local, List<TimelineKeyRef> outKeys, out float time)
    {
        outKeys.Clear();
        time = 0.0f;
        int row = RowAtY(local.Y);
        if (row < 0)
        {
            return false;
        }

        List<float> times = [];
        List<List<TimelineKeyRef>> keys = [];
        GetRowKeys(row, times, keys);
        float best = HitRadius + 1.0f;
        int found = -1;
        for (int i = 0; i < times.Count; i++)
        {
            float d = CoreMath.Abs(KeyPoint(row, times[i]).X - local.X);
            if ((d <= HitRadius) && (d < best))
            {
                best = d;
                found = i;
            }
        }

        if (found < 0)
        {
            return false;
        }

        outKeys.AddRange(keys[found]);
        time = times[found];
        return true;
    }

    // The section under a point of the key area, where it is, and which part of it was pressed: -1
    // its start, 1 its end, 0 its body.
    private bool SectionAt(Float2 local, out TimelineSectionRef outSection, out float start,
        out float length, out int part)
    {
        outSection = default;
        start = 0.0f;
        length = 0.0f;
        part = 0;
        int row = RowAtY(local.Y);
        if ((row < 0) || (m_source == null))
        {
            return false;
        }

        int channel = Rows[row].Channel;
        if ((channel < 0) || !m_source.IsSectionChannel(channel))
        {
            return false;
        }

        List<TimelineSection> sections = [];
        m_source.GetSections(channel, sections);

        // The last drawn is on top: looked for from the end.
        for (int i = sections.Count - 1; i >= 0; i--)
        {
            Rect bar = SectionBar(row, sections[i].Start, sections[i].Length);
            if ((local.X < (bar.X - SectionEdge)) || (local.X > (bar.Right + SectionEdge))
                || (local.Y < bar.Y) || (local.Y > bar.Bottom))
            {
                continue;
            }

            outSection = new TimelineSectionRef(channel, i);
            start = sections[i].Start;
            length = sections[i].Length;

            // A short bar keeps a middle to move it by.
            float edge = CoreMath.Min(SectionEdge, bar.Width / 3.0f);
            part = (local.X <= (bar.X + edge))
                ? -1
                : ((local.X >= (bar.Right - edge)) ? 1 : 0);
            return true;
        }

        return false;
    }

    // The pressed section moved or trimmed by the drag so far: on frames, kept in the clip.
    private void EditSectionTo(float x)
    {
        if (!m_hasSection)
        {
            return;
        }

        float delta = TimeAtX(x) - TimeAtX(m_pressAt.X);
        float duration = m_axis!.Duration;
        float end = m_sectionFromStart + m_sectionFromLength;
        float start = m_sectionFromStart;
        float length = m_sectionFromLength;
        if (m_drag == Drag.SectionMove)
        {
            start = CoreMath.Clamp(
                m_axis.Snap(m_sectionFromStart + delta),
                0.0f,
                CoreMath.Max(0.0f, duration - length));
        }
        else if (m_drag == Drag.SectionStart)
        {
            // The end stays.
            start = CoreMath.Clamp(m_axis.Snap(m_sectionFromStart + delta), 0.0f, end);
            length = end - start;
        }
        else
        {
            length = CoreMath.Clamp(m_axis.Snap(end + delta), start, duration) - start;
        }

        m_source!.PreviewSectionEdit(m_section, start, length);
        Invalidate();
    }

    private void MoveTo(float x)
    {
        float delta = TimeAtX(x) - TimeAtX(m_pressAt.X);

        // The pressed key on a frame, the rest kept apart.
        delta = m_axis!.Snap(m_anchorTime + delta) - m_anchorTime;

        // All kept in the clip.
        delta = CoreMath.Clamp(delta, -m_movingLow, m_axis.Duration - m_movingHigh);
        List<TimelineKeyRef> moved = [];
        m_source!.PreviewKeysMove(CollectionsMarshal.AsSpan(m_moving), delta, moved);
        m_selection.Clear();
        m_selection.AddRange(moved);
        Invalidate();
    }

    private void EndDrag(bool commit)
    {
        Drag drag = m_drag;
        m_drag = Drag.None;
        if (IsSectionDrag(drag) && (m_source != null))
        {
            if (commit)
            {
                m_source.CommitSectionEdit();
            }
            else
            {
                m_source.CancelSectionEdit();
            }

            Invalidate();
            return;
        }

        if ((drag != Drag.Keys) || (m_source == null))
        {
            return;
        }

        if (commit)
        {
            m_source.CommitKeysMove();
        }
        else
        {
            m_source.CancelKeysMove();
            m_selection.Clear();
            m_selection.AddRange(m_moving);
        }

        m_moving.Clear();
        Invalidate();
    }

    private sealed class RowNode
    {
        public string Path { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public uint Depth { get; set; }

        public int Channel { get; set; } = -1;

        // Indexes into m_nodes.
        public List<int> Children { get; } = [];
    }
}
