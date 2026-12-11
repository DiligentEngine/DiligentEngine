using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Inspector;

// Inspector: the GUI's inspector, built from the GUI's own widgets in a root of its own on the
// inspected GUI's context, which a host shows as a pane beside the root it inspects. The Elements
// tab lists the tree (live: rebuilt when its shape changes) over the selected node's details: what
// it is, its states with toggles that force them, its box, its styles grouped by rule with sheet
// and line (inherited ones under their ancestor), its reflected properties edited live as markup
// sets them, its bindings, commands and listeners, and how it measures. Picking (the host routes
// the pointer over the inspected root here while it is on) outlines what is under the pointer, the
// wheel walking out and in through what holds it, and a click selects it. The Frames tab draws the
// frame costs the host records. The host draws DrawOverTarget over the inspected root: the box
// model of the node under the pointer and of the one selected.
//
// WHAT THE PORT CHANGED. The inspector is IDisposable where the Beef had a destructor, and what it
// disposes is its root, the one thing that holds anything of the GUI's (its element slots and its
// bindings); the model goes with the collector, so the Beef's careful "the views hold the model:
// they go before it" is no longer an order anyone has to keep. The node selected is held through
// the element reference alone, with no table reference counted, and GetRootRef is gone with the
// counting: Root is the root.

/// How the inspector writes: its font (a family the host's font service knows) and size.
public sealed class InspectorOptions
{
    public string FontFamily { get; set; } = "Roboto";

    public float FontSize { get; set; } = 13.0f;

    public void Set(InspectorOptions other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        FontFamily = other.FontFamily;
        FontSize = other.FontSize;
    }
}

/// The last few seconds of frame costs, drawn as stacked bars (style, layout, draw).
public sealed class FramesGraph : UIWidget
{
    public const int Frames = 240;

    private readonly List<Sample> m_samples = [];
    private int m_next;

    public FramesGraph()
    {
        Tag = "framesgraph";
    }

    public int SampleCount => m_samples.Count;

    public void Record(FrameStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        Sample s = new Sample((float)stats.StyleMs, (float)stats.LayoutMs, (float)stats.DrawMs);
        if (m_samples.Count < Frames)
        {
            m_samples.Add(s);
        }
        else
        {
            m_samples[m_next] = s;
            m_next = (m_next + 1) % Frames;
        }

        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        VGContext g = ctx.VG;
        Rect local = localBounds;
        g.FillRect(local.ToRectangle(), new Color(0.08f, 0.09f, 0.11f, 1.0f));

        // A line at 16.7 ms (a 60 Hz frame); the bars scale to the larger of it and the worst.
        float worst = 16.7f;
        foreach (Sample s in m_samples)
        {
            worst = CoreMath.Max(worst, s.Style + s.Layout + s.Draw);
        }

        float scale = local.Height / worst;
        float budget = local.Bottom - (16.7f * scale);
        g.FillRect(
            new Rectangle(local.X, budget, local.Width, 1.0f),
            new Color(1.0f, 1.0f, 1.0f, 0.25f));
        float w = local.Width / Frames;
        Color[] colors =
        [
            new Color(0.95f, 0.65f, 0.25f, 1.0f),
            new Color(0.35f, 0.8f, 0.45f, 1.0f),
            new Color(0.4f, 0.6f, 1.0f, 1.0f),
        ];

        for (int i = 0; i < m_samples.Count; i++)
        {
            Sample s = m_samples[(m_samples.Count < Frames) ? i : (m_next + i) % Frames];
            float x = local.X + (i * w);
            float y = local.Bottom;
            float[] ms = [s.Style, s.Layout, s.Draw];
            for (int k = 0; k < 3; k++)
            {
                float h = ms[k] * scale;
                g.FillRect(
                    new Rectangle(x, y - h, CoreMath.Max(w - 0.5f, 0.5f), h), colors[k]);
                y -= h;
            }
        }
    }

    private readonly struct Sample
    {
        public Sample(float style, float layout, float draw)
        {
            Style = style;
            Layout = layout;
            Draw = draw;
        }

        public float Style { get; }

        public float Layout { get; }

        public float Draw { get; }
    }
}

public sealed partial class Inspector : IDisposable
{
    // The states the details' toggles force for the style pass.
    private static readonly (string Name, uint State)[] Forceable =
    [
        (":hover", Node.StateHover),
        (":active", Node.StateActive),
        (":focus", Node.StateFocus),
        (":focus-visible", Node.StateFocusVisible),
        (":checked", Node.StateChecked),
        (":disabled", Node.StateDisabled),
    ];

    private readonly InspectorOptions m_options = new InspectorOptions();
    private readonly StyleManager m_styles = new StyleManager();

    /// The rows: the tree less its folded branches.
    private readonly List<TreeEntry> m_entries = [];

    /// The folded branches (by identity; forgotten once gone).
    private readonly List<Node> m_collapsed = [];

    /// The node under the pointer, then what holds it, outward.
    private readonly List<Node> m_hoverPath = [];

    private readonly CachedFont? m_font;
    private readonly SceneRoot m_root;

    /// Not owned: the host's.
    private SceneRoot? m_target;

    /// Edits its rules (the styles' fields).
    private StyleManager? m_targetStyles;

    /// An edit wants the details shown again.
    private bool m_detailsStale;

    private StringListModel? m_model;
    private Panel? m_shell;
    private CheckBox? m_pick;
    private Label? m_queryCount;
    private ListView? m_tree;
    private Panel? m_details;
    private FramesGraph? m_frames;
    private ulong m_signature;
    private ulong m_refreshes;

    /// The node selected, held weakly as its GUI holds it.
    private Node.ElementRef m_selected;

    /// When the node has no element table to hold it weakly.
    private Node? m_selectedRaw;

    /// Compared, never followed.
    private Node? m_detailsFor;

    private bool m_selecting;
    private bool m_picking;
    private int m_hoverLevel;
    private bool m_disposed;

    /// An inspector in a root of its own on `context`, writing in `fontService`'s font (null:
    /// none) as `options` say (copied; null: the defaults).
    public Inspector(GUIContext context, IFontService? fontService,
        InspectorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (options != null)
        {
            m_options.Set(options);
        }

        m_root = new SceneRoot(context);
        m_font = fontService?.GetFont(m_options.FontFamily, m_options.FontSize);
        m_root.DebugFont = m_font;
        m_styles.FontService = fontService;
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, "theme", theme);
        m_styles.UserAgentSheet = theme;
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(Sheet(), "inspector", sheet);
        m_styles.StyleSheet = sheet;
        Build();
    }

    public SceneRoot? Target => m_target;

    public SceneRoot Root => m_root;

    public StyleManager Styles => m_styles;

    public int TreeRowCount => m_entries.Count;

    /// The node selected while it lives (null once it is gone).
    public Node? Selected
    {
        get
        {
            if (m_selected.Table != null)
            {
                return m_selected.Table.Resolve(m_selected.Slot, m_selected.Generation);
            }

            return ((m_selectedRaw != null) && (m_target != null)
                && Contains(m_target, m_selectedRaw)) ? m_selectedRaw : null;
        }
    }

    public bool Picking
    {
        get => m_picking;

        set
        {
            m_picking = value;
            m_hoverPath.Clear();
            if (m_pick != null)
            {
                m_pick.Checked = value;
            }

            m_target?.Invalidate();
        }
    }

    /// What picking outlines (null when nothing, or when it is gone since the pointer moved).
    public Node? Hovered
    {
        get
        {
            if (!m_picking || (m_hoverLevel >= m_hoverPath.Count) || (m_target == null))
            {
                return null;
            }

            Node node = m_hoverPath[m_hoverLevel];
            return Contains(m_target, node) ? node : null;
        }
    }

    /// What it inspects: a root and the style manager that styles it (for the styles' origins).
    public void Inspect(SceneRoot? target, StyleManager? targetStyles)
    {
        m_target = target;
        m_targetStyles = targetStyles;
        m_signature = 0;
        Select(null);
    }

    /// Once a frame, before its root's style pass: the tree when its shape changed, the details
    /// now and then (values move).
    public void Refresh()
    {
        if (m_target == null)
        {
            return;
        }

        m_refreshes++;

        // The shape's signature walks the tree: a few times a second.
        if (m_refreshes % 10 == 1)
        {
            ulong signature = Signature(m_target);
            if (signature != m_signature)
            {
                m_signature = signature;
                RebuildTree();
            }
        }

        // The details again when the selection changed, and now and then for values that moved,
        // but not under a field being edited there.
        Node? selected = Selected;
        if (!ReferenceEquals(selected, m_detailsFor) || m_detailsStale
            || ((m_refreshes % 60 == 0) && !EditingDetails()))
        {
            RebuildDetails();
        }
    }

    /// Folds `node`'s branch away in the tree (its descendants leave the list) or opens it.
    public void SetCollapsed(Node? node, bool collapsed)
    {
        if ((node == null) || (IsCollapsed(node) == collapsed))
        {
            return;
        }

        if (collapsed)
        {
            m_collapsed.Add(node);
        }
        else
        {
            for (int i = 0; i < m_collapsed.Count; i++)
            {
                if (ReferenceEquals(m_collapsed[i], node))
                {
                    m_collapsed.RemoveAt(i);
                    break;
                }
            }
        }

        if (m_target != null)
        {
            RebuildTree();
        }
    }

    public bool IsCollapsed(Node node)
    {
        foreach (Node n in m_collapsed)
        {
            if (ReferenceEquals(n, node))
            {
                return true;
            }
        }

        return false;
    }

    public void Select(Node? node)
    {
        // What holds it opens, so its row shows.
        bool opened = false;
        for (Node? n = node?.Parent; n != null; n = n.Parent)
        {
            for (int i = 0; i < m_collapsed.Count; i++)
            {
                if (ReferenceEquals(m_collapsed[i], n))
                {
                    m_collapsed.RemoveAt(i);
                    opened = true;
                    break;
                }
            }
        }

        if (opened && (m_target != null))
        {
            RebuildTree();
        }

        m_selected = (node != null) ? node.TakeElementRef() : default;
        m_selectedRaw = node;
        if ((node != null) && (m_tree != null))
        {
            for (int i = 0; i < m_entries.Count; i++)
            {
                if (ReferenceEquals(m_entries[i].Target, node))
                {
                    m_selecting = true;
                    m_tree.SelectedItem = i;
                    m_tree.ScrollToItem(i);
                    m_selecting = false;
                }
            }
        }

        RebuildDetails();
    }

    /// The pointer at `world` (the inspected root's world) while picking: what is under it.
    public void PickHover(Float2 world)
    {
        if (!m_picking || (m_target == null))
        {
            return;
        }

        List<Node> path = [];
        for (Node? n = m_target.OverFind(world);
            (n != null) && !ReferenceEquals(n, m_target);
            n = n.Parent)
        {
            path.Add(n);
        }

        if ((path.Count == m_hoverPath.Count)
            && ((path.Count == 0) || ReferenceEquals(path[0], m_hoverPath[0])))
        {
            return;
        }

        m_hoverPath.Clear();
        m_hoverPath.AddRange(path);
        m_hoverLevel = 0;
        m_target.Invalidate();
    }

    /// The wheel while picking: out to what holds the node (up) or back in (down).
    public void PickWheel(float delta)
    {
        if (!m_picking || (m_hoverPath.Count == 0))
        {
            return;
        }

        int level = m_hoverLevel + ((delta > 0.0f) ? 1 : -1);
        m_hoverLevel = (int)CoreMath.Clamp(level, 0, m_hoverPath.Count - 1);
        m_target?.Invalidate();
    }

    /// A click while picking: selects what is outlined and stops picking.
    public void PickClick()
    {
        if (!m_picking)
        {
            return;
        }

        Node? picked = Hovered;
        Picking = false;
        if (picked != null)
        {
            Select(picked);
        }
    }

    /// Selects the first widget `selector` matches in the inspected root (the query field's
    /// Enter); how many it matched.
    public int SelectQuery(ReadOnlySpan<char> selector)
    {
        if (m_target == null)
        {
            return 0;
        }

        List<Node> found = [];
        Queries.Query(m_target, selector, found);
        if (m_queryCount != null)
        {
            m_queryCount.Text =
                string.Create(CultureInfo.InvariantCulture, $"{found.Count} found");
        }

        if (found.Count != 0)
        {
            Select(found[0]);
        }

        return found.Count;
    }

    /// The frames tab's next bar (the inspected root's last frame).
    public void RecordFrame(FrameStats stats) => m_frames?.Record(stats);

    /// Over the inspected root, drawn in its world with the canvas untransformed: the box model
    /// (margin orange, padding green, content blue) of what picking outlines, else of the node
    /// selected, with its name.
    public void DrawOverTarget(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Node? node = Hovered ?? Selected;
        if ((node == null) || !node.IsTreeVisible)
        {
            return;
        }

        VGContext g = ctx.VG;
        Transform2D world = node.WorldTransform;
        Thickness m = node.Margin;
        Rect border = node.LocalBounds;
        Rect margin = new Rect(
            -m.Left,
            -m.Top,
            border.Width + m.TotalHorizontal,
            border.Height + m.TotalVertical);
        Rect content = node.ContentBounds;
        g.FillRect(
            world.TransformRect(margin).ToRectangle(), new Color(1.0f, 0.6f, 0.2f, 0.25f));
        g.FillRect(
            world.TransformRect(border).ToRectangle(), new Color(0.3f, 0.85f, 0.4f, 0.25f));
        g.FillRect(
            world.TransformRect(content).ToRectangle(), new Color(0.35f, 0.55f, 1.0f, 0.3f));
        Rect box = world.TransformRect(border);
        g.StrokeRect(box.ToRectangle(), new Color(0.35f, 0.55f, 1.0f, 0.9f), 1.0f);
        if (m_font == null)
        {
            return;
        }

        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"{Queries.Label(node)}  {(int)node.Size.X}x{(int)node.Size.Y}");
        float width = (7.0f * text.Length) + 10.0f;
        float y = (box.Y >= 20.0f) ? (box.Y - 20.0f) : box.Bottom;
        g.FillRect(
            new Rectangle(box.X, y, width, 20.0f), new Color(0.05f, 0.06f, 0.08f, 0.9f));
        g.DrawText(
            text,
            m_font,
            new Rectangle(box.X + 5.0f, y, width - 5.0f, 20.0f),
            TextAlignment.Left,
            VerticalAlignment.Middle,
            new Color(0.85f, 0.9f, 1.0f, 1.0f));
    }

    /// The details' rows (for tests): each label's and field's text, in order, added to
    /// `outLines`.
    public void DetailsText(List<string> outLines)
    {
        ArgumentNullException.ThrowIfNull(outLines);

        if (m_details != null)
        {
            DetailsTextOf(m_details, outLines);
        }
    }

    /// Its root goes, which is what holds anything of the GUI's: its element slots and its
    /// bindings. The Beef's destructor emptied the root first so the views went before the model;
    /// nothing here depends on that order.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_root.Dispose();
        m_model = null;
    }

    private static void DetailsTextOf(Node node, List<string> outLines)
    {
        if (node is Label label)
        {
            outLines.Add(label.Text);
        }
        else if (node is TextField field)
        {
            outLines.Add(field.Text);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                DetailsTextOf(child, outLines);
            }
        }
    }

    // Whether `node` is in the tree under `root` (a reference checked before it is used).
    private static bool Contains(Node root, Node node)
    {
        if (ReferenceEquals(root, node))
        {
            return true;
        }

        for (int i = 0; i < root.ChildCount; i++)
        {
            Node? child = root.GetChildAt(i);
            if ((child != null) && Contains(child, node))
            {
                return true;
            }
        }

        return false;
    }

    // The tree's shape: each node and its children's arrangement, hashed in order.
    //
    // WHERE THE BEEF HASHED THE NODE'S ADDRESS, this hashes its IDENTITY HASH
    // (RuntimeHelpers.GetHashCode), which is what a managed runtime has instead of a pointer and
    // changes for the same reason: a different node is a different number.
    private static ulong Signature(Node root)
    {
        ulong hash = Hashing.FnvOffsetBasis;
        SignatureOf(root, ref hash);
        return hash;
    }

    private static void SignatureOf(Node node, ref ulong hash)
    {
        Span<byte> bytes = stackalloc byte[8];
        BitConverter.TryWriteBytes(bytes, RuntimeHelpers.GetHashCode(node));
        BitConverter.TryWriteBytes(bytes[4..], node.ChildrenGeneration);
        hash = Hashing.HashBytes(bytes, hash);
        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                SignatureOf(child, ref hash);
            }
        }
    }

    // The focus is in the details (a property being edited).
    private bool EditingDetails()
    {
        for (Node? n = m_root.EventDispatcher.FocusNode; n != null; n = n.Parent)
        {
            if (ReferenceEquals(n, m_details))
            {
                return true;
            }
        }

        return false;
    }
}
