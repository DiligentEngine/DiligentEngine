using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.GUI;

// The graph view: a graph source's nodes on a canvas that pans and zooms over a grid. A node is a
// widget (its header, title and a row per pin, which the sheet styles), made only while it is in
// view and reused as the view moves; a node never seen is made once to learn its size. The canvas
// runs left to right in every language, as a dopesheet's time does: where the nodes are placed is
// the graph's, so inputs stay on a node's left and outputs on its right, and only its text follows
// the language. Mouse first:
//   - a click selects a node (Shift or Ctrl adds or takes it away), a drag from nothing selects by
//     a box (Shift or Ctrl adding to what is selected);
//   - a drag moves the selected nodes (one gesture through the source, on the grid where it snaps;
//     Escape cancels it);
//   - a drag from a pin links it: the source is asked of each pin, which it answers allowed or
//     refused (and why) and which links it would replace, so the pins that fit are lit, the rest
//     dimmed, a link about to be replaced faded and a refusal's reason shown; a drag from an input
//     that has a link takes that link's end, to rewire it or, dropped on nothing, let it go;
//   - a drag from just outside a node's edge links it to another node (a state machine's
//     transition), where the source takes node links: a straight arrow between their borders, the
//     two ways kept apart, a node to itself when the drag leaves it and comes back;
//   - a click on a link selects it (Shift or Ctrl adds or takes it away);
//   - a link dropped on nothing opens the picker of the kinds of node with a pin that fits, the
//     node chosen made there, linked to it, in one change;
//   - the menu over nothing adds a node (the picker: by category, with a search), pastes, and
//     frames every node or the selection; a node's copies, duplicates, deletes and begins a node
//     link (then the link follows the pointer until a click ends it); a link's deletes it;
//   - Delete deletes the selected nodes and links, Escape cancels a drag or clears the selection,
//     Ctrl+C copies the selected nodes and Ctrl+V pastes them at the pointer, as the property
//     grid's;
//   - a frame (a titled, tinted box behind the nodes; with a body, a comment) moves by its title,
//     the nodes and frames inside it moving with it, and resizes from its edges, each one change; a
//     double click on its title or its body edits it in place.
//   - a double click on a node is the application's (a subgraph opened);
//   - the wheel zooms about the pointer within limits, a middle drag pans.
// Frames' boxes are drawn by the view under the links, their titles and bodies widgets over them.
// Links are drawn by the view under the nodes, culled to it, each pin's place kept from when its
// node was last laid out. The application may highlight nodes and links (a state machine's active
// state). Read only, it selects and does not edit.

[GuiReflect(true)]
public partial class GraphView : UIWidget, IGraphSourceClient
{
    public const float DragThreshold = 3.0f;

    /// How near a pin a press or a drop takes it (at least; the pin's own size when larger).
    public const float PinReachLeast = 9.0f;

    /// How far outside a node's edge a press begins a node link.
    public const float EdgeReach = 7.0f;

    /// How near a link a click selects it.
    public const float LinkReach = 5.0f;

    /// How far apart a node link and its reverse are drawn.
    public const float ParallelGap = 6.0f;

    /// How far inside a frame's edge a press resizes it.
    public const float FrameEdge = 6.0f;

    /// The least a frame is resized to, in the graph's units.
    public const float FrameMinWidth = 80.0f;
    public const float FrameMinHeight = 48.0f;

    /// How far past its edges nodes are made before they come into view.
    public const float ViewMargin = 64.0f;

    // A frame's edges a press is on (several at a corner).
    private const byte EdgeLeftBit = 1;
    private const byte EdgeTopBit = 2;
    private const byte EdgeRightBit = 4;
    private const byte EdgeBottomBit = 8;

    private readonly List<GraphId> m_selection = [];

    // Made, waiting to be reused.
    private readonly List<GraphNodeWidget> m_pool = [];
    private readonly List<GraphId> m_selectedLinks = [];
    private readonly List<GraphId> m_highlightedNodes = [];
    private readonly List<GraphId> m_highlightedLinks = [];
    private readonly List<GraphId> m_selectedFrames = [];

    // The frames a box adds to.
    private readonly List<GraphId> m_frameBoxBase = [];

    // What a move moves: the selected nodes, and those inside the selected frames.
    private readonly List<GraphId> m_moveNodes = [];
    private readonly List<GraphId> m_moveFrames = [];

    // What a box adds to.
    private readonly List<GraphId> m_boxBase = [];
    private readonly GraphLinkCheck m_targetCheck = new();

    // Each pin's (or node's) answer, asked once per drag.
    private readonly Dictionary<GraphId, bool> m_fits = [];

    // A refusal's reason.
    private readonly Text m_text = new();

    // Not owned: the source outlives the view or is set to null first.
    private IGraphSource? m_source;
    private bool m_readOnly;
    private Float2 m_pan;
    private float m_zoom = 1.0f;
    private float m_zoomMin = 0.2f;
    private float m_zoomMax = 2.0f;
    private float m_gridSize = 16.0f;
    private bool m_snap = true;

    // FrameAll's: fitting every node until the canvas is moved.
    private bool m_fitting;
    private System.Action? m_onSelectionChanged;
    private System.Action<GraphId>? m_onNodeDoubleClick;

    // The nodes made, by id.
    private Dictionary<GraphId, GraphNodeWidget> m_live = [];

    // Each node's size as last measured.
    private Dictionary<GraphId, Float2> m_sizes = [];

    // Each pin's place, by pin id.
    private Dictionary<GraphId, PinPlace> m_pins = [];
    private Dictionary<GraphId, GraphFrameWidget> m_frameWidgets = [];

    // The frame pressed by its title.
    private GraphId m_pressedFrame;
    private GraphId m_resizeFrame;
    private byte m_resizeEdges;

    // The graph's.
    private Rect m_resizeFrom;
    private Rect m_resizeTo;
    private Drag m_drag = Drag.None;

    // Where the gesture began, its own space.
    private Float2 m_pressAt;
    private Float2 m_boxTo;

    // The node pressed.
    private GraphId m_pressed;

    // Its place in the graph when the move began.
    private Float2 m_pressedFrom;

    // Shift or Ctrl held at the press.
    private bool m_additive;
    private Float2 m_panFrom;

    // A link dragged: from a pin (or, a node link, a node), or an existing link's input end.
    private GraphLinkKind m_linkKind = GraphLinkKind.Pins;
    private GraphId m_anchorNode;
    private GraphId m_anchorPin;

    // The anchor is the link's From end.
    private bool m_anchorOutput = true;

    // The link whose end is carried.
    private GraphId m_relinking;

    // The input it came off.
    private GraphId m_relinkFrom;

    // Past the threshold.
    private bool m_linkMoved;

    // A node link's pointer left its node (so it may come back to it).
    private bool m_leftAnchor;
    private Float2 m_linkTo;
    private GraphId m_target;

    // Begun from a menu: it follows the pointer until a click.
    private bool m_sticky;

    // Where the pointer was last over it, its own space.
    private Float2 m_pointer;
    private bool m_pointerInside;
    private Menu? m_menu;
    private GraphNodePicker? m_picker;

    // Where the node picked goes, the graph's.
    private Float2 m_pickAt;

    // The pin it is linked from.
    private GraphId m_pickFrom;

    public GraphView()
    {
        Tag = "graphview";
        TabFocusable = true;
        ClipChildren = true;

        // The nodes at their points on the canvas, which stays left to right.
        PlacesChildren = true;
    }

    private enum Drag : byte
    {
        None,

        /// Pressed on a node, not moved past the threshold.
        Pending,

        Nodes,
        Box,
        Pan,
        Link,
        Resize,
    }

    /// The graph it shows and edits (not owned: the source outlives the view or is set to null
    /// first).
    public IGraphSource? Source
    {
        get => m_source;
        set
        {
            m_source?.RemoveGraphClient(this);
            m_source = value;
            m_source?.AddGraphClient(this);
            m_selection.Clear();
            m_selectedLinks.Clear();
            m_selectedFrames.Clear();
            m_sizes.Clear();
            m_pins.Clear();
            RequestLayout();
        }
    }

    /// Read only: it selects, and moves and edits nothing.
    public bool IsReadOnly
    {
        get => m_readOnly;
        set => m_readOnly = value;
    }

    /// The graph's point at its content box's top-left.
    public Float2 Pan
    {
        get => m_pan;
        set
        {
            m_fitting = false;
            m_pan = value;
            RequestLayout();
        }
    }

    public float Zoom => m_zoom;

    public float ZoomMin => m_zoomMin;

    public float ZoomMax => m_zoomMax;

    /// The grid's cell in the graph's units, what a move snaps to when it snaps.
    [GuiProperty("grid-size")]
    public float GridSize
    {
        get => m_gridSize;
        set
        {
            m_gridSize = CoreMath.Max(1.0f, value);
            Invalidate();
        }
    }

    public bool SnapToGrid
    {
        get => m_snap;
        set => m_snap = value;
    }

    /// Whether it still fits every node (FrameAll, the canvas not moved since).
    public bool IsFitting => m_fitting;

    public IReadOnlyList<GraphId> SelectedFrames => m_selectedFrames;

    public IReadOnlyList<GraphId> SelectedNodes => m_selection;

    public IReadOnlyList<GraphId> SelectedLinks => m_selectedLinks;

    /// Whether a link is being dragged, and what the source said of where it would end (Allowed
    /// false with no reason: it is over nothing).
    public bool IsLinking => m_drag == Drag.Link;

    public GraphLinkCheck LinkCheck => m_targetCheck;

    public bool IsNodePickerOpen
    {
        get
        {
            EventDispatcher? dispatcher = m_picker?.EventDispatcher;
            return (dispatcher != null) && dispatcher.IsPopupOpen(m_picker!);
        }
    }

    public GraphNodePicker? NodePicker => m_picker;

    /// The context menu while it is open; null when it is not.
    public Menu? Menu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// How many node widgets are made now (those in view), and how many wait to be reused.
    public int MadeNodeCount => m_live.Count;

    public int PooledNodeCount => m_pool.Count;

    /// The size a node is taken to have before it was measured.
    public static Float2 EstimatedNodeSize() => new Float2(160.0f, 80.0f);

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("grid");
        outParts.Add("grid-major");
        outParts.Add("node-link");
        outParts.Add("link-selected");
        outParts.Add("link-highlight");
        outParts.Add("link-drag");
        outParts.Add("link-refused");
        outParts.Add("selection-box");
    }

    /// The zoom (within its limits), the graph's point at `about` (its own space) kept in place.
    public void SetZoom(float zoom, Float2 about)
    {
        m_fitting = false;
        Float2 held = ViewToGraph(about);
        m_zoom = CoreMath.Clamp(zoom, m_zoomMin, m_zoomMax);
        Rect box = ContentBounds;
        m_pan = new Float2(
            held.X - ((about.X - box.X) / m_zoom), held.Y - ((about.Y - box.Y) / m_zoom));
        RequestLayout();
    }

    public void SetZoom(float zoom) =>
        SetZoom(zoom, new Float2(ContentBounds.X, ContentBounds.Y));

    public void SetZoomLimits(float least, float most)
    {
        m_zoomMin = CoreMath.Max(0.01f, least);
        m_zoomMax = CoreMath.Max(m_zoomMin, most);
        SetZoom(m_zoom);
    }

    public Float2 GraphToView(Float2 graph)
    {
        Rect box = ContentBounds;
        return new Float2(
            box.X + ((graph.X - m_pan.X) * m_zoom), box.Y + ((graph.Y - m_pan.Y) * m_zoom));
    }

    public Float2 ViewToGraph(Float2 local)
    {
        Rect box = ContentBounds;
        return new Float2(
            m_pan.X + ((local.X - box.X) / m_zoom), m_pan.Y + ((local.Y - box.Y) / m_zoom));
    }

    /// Fits every node in view (at most at the zoom of 1), and goes on fitting them as it is laid
    /// out (its size settling, its nodes measured) until the canvas is moved: a press or the wheel
    /// in it, or code setting its pan or zoom.
    public void FrameAll()
    {
        m_fitting = true;
        Frame(false);
        RequestLayout();
    }

    /// Fits the selected nodes in view; every node with none selected.
    public void FrameSelection()
    {
        m_fitting = false;
        Frame(m_selection.Count != 0);
    }

    /// Deletes the selected nodes (and their links), then the selected links left; false when
    /// nothing went.
    public bool DeleteSelected()
    {
        if ((m_source == null) || m_readOnly)
        {
            return false;
        }

        bool any = false;
        if (m_selection.Count != 0)
        {
            any = m_source.DeleteNodes(CollectionsMarshal.AsSpan(m_selection));
        }

        if (m_selectedLinks.Count != 0)
        {
            // Those the nodes did not take with them.
            List<GraphLinkInfo> links = [];
            m_source.GetLinks(links);
            List<GraphId> left = [];
            foreach (GraphId link in m_selectedLinks)
            {
                foreach (GraphLinkInfo at in links)
                {
                    if (at.Id == link)
                    {
                        left.Add(link);
                    }
                }
            }

            if (left.Count != 0)
            {
                any = m_source.Disconnect(CollectionsMarshal.AsSpan(left)) || any;
            }
        }

        if (m_selectedFrames.Count != 0)
        {
            any = m_source.DeleteFrames(CollectionsMarshal.AsSpan(m_selectedFrames)) || any;
        }

        return any;
    }

    /// Copies the selected nodes (and the links among them) to the clipboard as the source's text.
    public bool CopySelected()
    {
        IClipboard? clipboard = EventDispatcher?.Clipboard;
        if ((m_source == null) || (clipboard == null) || (m_selection.Count == 0))
        {
            return false;
        }

        string text = m_source.CopyNodes(CollectionsMarshal.AsSpan(m_selection));
        if (text.Length == 0)
        {
            return false;
        }

        clipboard.SetText(text);
        return true;
    }

    /// Pastes the clipboard's nodes, their top-left at `at` (the graph's), selecting them.
    public bool PasteAt(Float2 at)
    {
        IClipboard? clipboard = EventDispatcher?.Clipboard;
        if ((m_source == null) || m_readOnly || (clipboard == null) || !clipboard.HasText)
        {
            return false;
        }

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        clipboard.GetText(text);
        List<GraphId> made = [];
        if (!m_source.PasteNodes(text.ToString(), at, made))
        {
            return false;
        }

        Reselect(made);
        ReselectLinks([]);
        return true;
    }

    /// Copies and pastes the selected nodes beside them, selecting the copies (the clipboard
    /// kept).
    public bool DuplicateSelected()
    {
        if ((m_source == null) || m_readOnly || (m_selection.Count == 0))
        {
            return false;
        }

        string text = m_source.CopyNodes(CollectionsMarshal.AsSpan(m_selection));
        if (text.Length == 0)
        {
            return false;
        }

        bool any = false;
        Float2 corner = new Float2(0.0f, 0.0f);
        foreach (GraphId node in m_selection)
        {
            GraphNodeInfo? info = m_source.GetNode(node);
            if (info != null)
            {
                corner = any
                    ? new Float2(
                        CoreMath.Min(corner.X, info.Position.X),
                        CoreMath.Min(corner.Y, info.Position.Y))
                    : info.Position;
                any = true;
            }
        }

        List<GraphId> made = [];
        float step = 2.0f * m_gridSize;
        if (!m_source.PasteNodes(
            text, new Float2(corner.X + step, corner.Y + step), made))
        {
            return false;
        }

        Reselect(made);
        return true;
    }

    /// Makes a node of `type` at `at` (the graph's), linked from pin `linkFrom` when it is not 0,
    /// selecting it; its id, 0 when it was not made.
    public GraphId AddNode(ReadOnlySpan<char> type, Float2 at, GraphId linkFrom = 0)
    {
        if ((m_source == null) || m_readOnly)
        {
            return 0;
        }

        Float2 place = m_snap
            ? new Float2(
                CoreMath.Round(at.X / m_gridSize) * m_gridSize,
                CoreMath.Round(at.Y / m_gridSize) * m_gridSize)
            : at;
        GraphId made = m_source.CreateNode(type, place, linkFrom);
        if (made != 0)
        {
            SelectOnly(made);
            ReselectLinks([]);
        }

        return made;
    }

    /// Where a frame is, in its own space (as it is being resized, while it is); empty when there
    /// is no such frame.
    public Rect FrameRect(GraphId frame)
    {
        GraphFrameInfo info = new GraphFrameInfo();
        if (!FindFrame(frame, info))
        {
            return default;
        }

        Rect graph = ((m_drag == Drag.Resize) && (frame == m_resizeFrame))
            ? m_resizeTo
            : new Rect(info.Position.X, info.Position.Y, info.Size.X, info.Size.Y);
        Float2 at = GraphToView(new Float2(graph.X, graph.Y));
        return new Rect(at.X, at.Y, graph.Width * m_zoom, graph.Height * m_zoom);
    }

    public GraphFrameWidget? GetFrameWidget(GraphId frame) =>
        m_frameWidgets.TryGetValue(frame, out GraphFrameWidget? widget) ? widget : null;

    public void SetSelectedFrames(ReadOnlySpan<GraphId> frames)
    {
        List<GraphId> next = [];
        foreach (GraphId frame in frames)
        {
            if (!Holds(next, frame))
            {
                next.Add(frame);
            }
        }

        ReselectFrames(next);
    }

    public bool IsFrameSelected(GraphId frame) => Holds(m_selectedFrames, frame);

    /// Makes a frame (with `comment`, a comment: a frame with a body) around the selected nodes,
    /// or at `at` (the graph's) with none selected, selecting it; its id, 0 when none was made.
    public GraphId AddFrame(Float2 at, bool comment = false)
    {
        if ((m_source == null) || m_readOnly)
        {
            return 0;
        }

        GraphFrameInfo frame = new GraphFrameInfo
        {
            Title = comment ? "Comment" : "Frame",
            Body = comment ? "Write here" : string.Empty,
            Position = at,
        };

        bool any = false;
        float left = 0.0f;
        float top = 0.0f;
        float right = 0.0f;
        float bottom = 0.0f;

        // Around the selected nodes, room for its title above them.
        foreach (GraphId node in m_selection)
        {
            GraphNodeInfo? info = m_source.GetNode(node);
            if (info != null)
            {
                Float2 size = NodeSize(node);
                left = any ? CoreMath.Min(left, info.Position.X) : info.Position.X;
                top = any ? CoreMath.Min(top, info.Position.Y) : info.Position.Y;
                right = any
                    ? CoreMath.Max(right, info.Position.X + size.X)
                    : (info.Position.X + size.X);
                bottom = any
                    ? CoreMath.Max(bottom, info.Position.Y + size.Y)
                    : (info.Position.Y + size.Y);
                any = true;
            }
        }

        if (any)
        {
            float margin = m_gridSize;
            float above = comment ? (3.0f * m_gridSize) : (2.0f * m_gridSize);
            frame.Position = new Float2(left - margin, top - above);
            frame.Size = new Float2(
                right - left + (2.0f * margin), bottom - top + above + margin);
        }
        else if (m_snap)
        {
            frame.Position = new Float2(
                CoreMath.Round(at.X / m_gridSize) * m_gridSize,
                CoreMath.Round(at.Y / m_gridSize) * m_gridSize);
        }

        GraphId made = m_source.CreateFrame(frame);
        if (made != 0)
        {
            GraphId[] only = [made];
            SetSelectedFrames(only);
        }

        return made;
    }

    /// Opens the node picker at `local` (its own space), the node chosen made there; with
    /// `fitting`, a pin, only the kinds a link from it reaches, the node linked to it. False when
    /// there is no kind to offer.
    public bool OpenNodePicker(Float2 local, GraphId fitting = 0)
    {
        if ((m_source == null) || m_readOnly)
        {
            return false;
        }

        List<GraphNodeType> types = [];
        m_source.GetNodeTypes(fitting, types);
        if (types.Count == 0)
        {
            return false;
        }

        m_picker ??= new GraphNodePicker();
        ShareTextStyle(m_picker, false);
        m_picker.SetTypes(types);
        m_pickAt = ViewToGraph(local);
        m_pickFrom = fitting;
        m_picker.SetOnChosen(type =>
        {
            string chosen = type.Type;
            EventDispatcher?.ClosePopup(m_picker!);
            _ = AddNode(chosen, m_pickAt, m_pickFrom);
        });

        PopupOptions options = new PopupOptions
        {
            TakesFocus = true,
            FitContent = true,
        };

        PopupAt(m_picker, local, options);
        return true;
    }

    /// Begins a node link from `node` that follows the pointer until a click ends it (a node's
    /// menu); false when the source takes none from it.
    public bool BeginNodeLink(GraphId node)
    {
        if ((m_source == null) || m_readOnly || (m_drag != Drag.None)
            || (m_source.GetNode(node) == null))
        {
            return false;
        }

        m_relinking = 0;
        m_relinkFrom = 0;
        m_target = 0;
        m_targetCheck.Clear();
        m_leftAnchor = false;
        m_fits.Clear();
        Rect at = NodeRect(node);
        m_linkTo = m_pointerInside ? m_pointer : new Float2(at.Right, at.Y);
        m_pressAt = m_linkTo;
        if (!BeginNodeLinkFrom(node))
        {
            return false;
        }

        m_sticky = true;
        m_linkMoved = true;
        RequestFocus();
        CapturePointer();
        return true;
    }

    /// A node's size as last measured (an estimate before it was).
    public Float2 NodeSize(GraphId node) =>
        m_sizes.TryGetValue(node, out Float2 size) ? size : EstimatedNodeSize();

    /// Where a node is, in its own space; empty when there is no such node.
    public Rect NodeRect(GraphId node)
    {
        GraphNodeInfo? info = m_source?.GetNode(node);
        if (info == null)
        {
            return default;
        }

        Float2 at = GraphToView(info.Position);
        Float2 size = NodeSize(node);
        return new Rect(at.X, at.Y, size.X * m_zoom, size.Y * m_zoom);
    }

    /// The topmost node at `local` (its own space); 0 when none.
    public GraphId HitNode(Float2 local)
    {
        if (m_source == null)
        {
            return 0;
        }

        List<GraphId> order = [];
        PaintOrder(order);
        for (int i = order.Count - 1; i >= 0; i--)
        {
            if (NodeRect(order[i]).Contains(local))
            {
                return order[i];
            }
        }

        return 0;
    }

    /// Where pin `pin` is drawn, in its own space, as its node was last laid out; false when the
    /// view has not laid it out.
    public bool PinPoint(GraphId pin, out Float2 outPoint)
    {
        outPoint = new Float2(0.0f, 0.0f);
        if (!m_pins.TryGetValue(pin, out PinPlace place) || (m_source == null))
        {
            return false;
        }

        GraphNodeInfo? node = m_source.GetNode(place.Node);
        if (node == null)
        {
            return false;
        }

        Float2 at = GraphToView(node.Position);
        outPoint = new Float2(
            at.X + (place.Offset.X * m_zoom), at.Y + (place.Offset.Y * m_zoom));
        return true;
    }

    /// The pin of a node in view at `local` (its own space); 0 when none.
    public GraphId HitPin(Float2 local) => NearestPin(local, PinReach);

    /// The line link `link` is drawn along, in its own space (a curve's points, or an edge with its
    /// arrow at the end), into `outPoints` (emptied first); false when an end has no place yet.
    public bool LinkPoints(GraphLinkInfo link, List<Float2> outPoints)
    {
        ArgumentNullException.ThrowIfNull(outPoints);

        outPoints.Clear();
        if (m_source == null)
        {
            return false;
        }

        if (link.Kind == GraphLinkKind.Nodes)
        {
            if ((m_source.GetNode(link.FromNode) == null)
                || (m_source.GetNode(link.ToNode) == null))
            {
                return false;
            }

            // Apart from its reverse; a second the same way further apart again.
            float gap = 0.0f;
            int before = 0;
            bool reverse = false;
            List<GraphLinkInfo> links = [];
            m_source.GetLinks(links);
            foreach (GraphLinkInfo at in links)
            {
                if ((at.Kind != GraphLinkKind.Nodes) || (link.FromNode == link.ToNode))
                {
                    continue;
                }

                if ((at.FromNode == link.ToNode) && (at.ToNode == link.FromNode))
                {
                    reverse = true;
                }

                if ((at.FromNode == link.FromNode) && (at.ToNode == link.ToNode)
                    && (at.Id < link.Id))
                {
                    before++;
                }
            }

            if (reverse || (before > 0))
            {
                gap = ParallelGap * (1.0f + (2.0f * before));
            }

            EdgePoints(NodeRect(link.FromNode), NodeRect(link.ToNode), gap, outPoints);
            return true;
        }

        if (!PinPoint(link.FromPin, out Float2 from) || !PinPoint(link.ToPin, out Float2 to))
        {
            return false;
        }

        CurvePoints(from, to, outPoints);
        return true;
    }

    /// The topmost link at `local` (its own space); 0 when none.
    public GraphId HitLink(Float2 local)
    {
        if (m_source == null)
        {
            return 0;
        }

        List<GraphLinkInfo> links = [];
        m_source.GetLinks(links);
        List<Float2> points = [];
        for (int l = links.Count - 1; l >= 0; l--)
        {
            if (!LinkPoints(links[l], points))
            {
                continue;
            }

            for (int i = 1; i < points.Count; i++)
            {
                Float2 a = points[i - 1];
                Float2 b = points[i];
                float vx = b.X - a.X;
                float vy = b.Y - a.Y;
                float lengthSq = (vx * vx) + (vy * vy);
                float t = (lengthSq > 0.0f)
                    ? ((((local.X - a.X) * vx) + ((local.Y - a.Y) * vy)) / lengthSq)
                    : 0.0f;
                t = CoreMath.Clamp(t, 0.0f, 1.0f);
                float dx = a.X + (vx * t) - local.X;
                float dy = a.Y + (vy * t) - local.Y;
                if (((dx * dx) + (dy * dy)) <= (LinkReach * LinkReach))
                {
                    return links[l].Id;
                }
            }
        }

        return 0;
    }

    /// A node's widget while it is made (in view); null when it is not.
    public GraphNodeWidget? GetNodeWidget(GraphId node) =>
        m_live.TryGetValue(node, out GraphNodeWidget? widget) ? widget : null;

    public void SetSelectedNodes(ReadOnlySpan<GraphId> nodes)
    {
        List<GraphId> next = [];
        foreach (GraphId node in nodes)
        {
            if ((m_source != null) && (m_source.GetNode(node) != null) && !Holds(next, node))
            {
                next.Add(node);
            }
        }

        Reselect(next);
    }

    public bool IsNodeSelected(GraphId node) => Holds(m_selection, node);

    public void SetSelectedLinks(ReadOnlySpan<GraphId> links)
    {
        List<GraphId> next = [];
        foreach (GraphId link in links)
        {
            if (!Holds(next, link))
            {
                next.Add(link);
            }
        }

        ReselectLinks(next);
    }

    public bool IsLinkSelected(GraphId link) => Holds(m_selectedLinks, link);

    public void SetHighlightedNodes(ReadOnlySpan<GraphId> nodes)
    {
        m_highlightedNodes.Clear();
        foreach (GraphId node in nodes)
        {
            m_highlightedNodes.Add(node);
        }

        RequestLayout();
    }

    public void SetHighlightedLinks(ReadOnlySpan<GraphId> links)
    {
        m_highlightedLinks.Clear();
        foreach (GraphId link in links)
        {
            m_highlightedLinks.Add(link);
        }

        Invalidate();
    }

    public bool IsNodeHighlighted(GraphId node) => Holds(m_highlightedNodes, node);

    public bool IsLinkHighlighted(GraphId link) => Holds(m_highlightedLinks, link);

    /// Told each time the selection changes.
    public void SetOnSelectionChanged(System.Action? callback) =>
        m_onSelectionChanged = callback;

    /// A double click on a node: the application's (a subgraph opened).
    public void SetOnNodeDoubleClick(System.Action<GraphId>? callback) =>
        m_onNodeDoubleClick = callback;

    public void OnGraphChanged()
    {
        if (m_source == null)
        {
            return;
        }

        // An undo may take nodes away.
        List<GraphId> kept = [];
        foreach (GraphId node in m_selection)
        {
            if (m_source.GetNode(node) != null)
            {
                kept.Add(node);
            }
        }

        if (kept.Count != m_selection.Count)
        {
            Reselect(kept);
        }

        List<GraphLinkInfo> links = [];
        m_source.GetLinks(links);
        List<GraphId> keptLinks = [];
        foreach (GraphId link in m_selectedLinks)
        {
            foreach (GraphLinkInfo at in links)
            {
                if (at.Id == link)
                {
                    keptLinks.Add(link);
                }
            }
        }

        if (keptLinks.Count != m_selectedLinks.Count)
        {
            ReselectLinks(keptLinks);
        }

        List<GraphFrameInfo> frames = [];
        m_source.GetFrames(frames);
        List<GraphId> keptFrames = [];
        foreach (GraphId frame in m_selectedFrames)
        {
            foreach (GraphFrameInfo at in frames)
            {
                if (at.Id == frame)
                {
                    keptFrames.Add(frame);
                }
            }
        }

        if (keptFrames.Count != m_selectedFrames.Count)
        {
            ReselectFrames(keptFrames);
        }

        RequestLayout();
        Invalidate();
    }

    private static bool Holds(List<GraphId> ids, GraphId id)
    {
        foreach (GraphId at in ids)
        {
            if (at == id)
            {
                return true;
            }
        }

        return false;
    }

    private void CapturePointer() => EventDispatcher?.CapturePointer(this);

    private void ReleasePointer() => EventDispatcher?.ReleasePointer(this);

    // The source's nodes in the order they are drawn: the selected last, over the rest.
    private void PaintOrder(List<GraphId> outOrder)
    {
        outOrder.Clear();
        List<GraphId> ids = [];
        m_source!.GetNodes(ids);
        foreach (GraphId id in ids)
        {
            if (!Holds(m_selection, id))
            {
                outOrder.Add(id);
            }
        }

        foreach (GraphId id in ids)
        {
            if (Holds(m_selection, id))
            {
                outOrder.Add(id);
            }
        }
    }

    private void Reselect(List<GraphId> next)
    {
        bool same = next.Count == m_selection.Count;
        for (int i = 0; same && (i < next.Count); i++)
        {
            same = Holds(m_selection, next[i]);
        }

        if (!ReferenceEquals(next, m_selection))
        {
            m_selection.Clear();
            m_selection.AddRange(next);
        }

        if (same)
        {
            return;
        }

        // Selected nodes stand on top.
        RequestLayout();
        Invalidate();
        m_onSelectionChanged?.Invoke();
    }

    private void ReselectLinks(List<GraphId> next)
    {
        bool same = next.Count == m_selectedLinks.Count;
        for (int i = 0; same && (i < next.Count); i++)
        {
            same = Holds(m_selectedLinks, next[i]);
        }

        if (!ReferenceEquals(next, m_selectedLinks))
        {
            m_selectedLinks.Clear();
            m_selectedLinks.AddRange(next);
        }

        if (same)
        {
            return;
        }

        Invalidate();
        m_onSelectionChanged?.Invoke();
    }

    private void ReselectFrames(List<GraphId> next)
    {
        bool same = next.Count == m_selectedFrames.Count;
        for (int i = 0; same && (i < next.Count); i++)
        {
            same = Holds(m_selectedFrames, next[i]);
        }

        if (!ReferenceEquals(next, m_selectedFrames))
        {
            m_selectedFrames.Clear();
            m_selectedFrames.AddRange(next);
        }

        if (same)
        {
            return;
        }

        RequestLayout();
        Invalidate();
        m_onSelectionChanged?.Invoke();
    }

    private void Toggle(GraphId node)
    {
        List<GraphId> next = [];
        foreach (GraphId at in m_selection)
        {
            if (at != node)
            {
                next.Add(at);
            }
        }

        if (next.Count == m_selection.Count)
        {
            next.Add(node);
        }

        Reselect(next);
    }

    private void SelectOnly(GraphId node)
    {
        List<GraphId> next = [];
        if (node != 0)
        {
            next.Add(node);
        }

        Reselect(next);
    }

    // Where a pin is in its node, as the node was last laid out.
    private struct PinPlace
    {
        public PinPlace(GraphId node, Float2 offset, GraphPinDirection direction,
            Color typeColor)
        {
            Node = node;
            Offset = offset;
            Direction = direction;
            TypeColor = typeColor;
        }

        public GraphId Node { get; set; }

        // In the node's space, unzoomed.
        public Float2 Offset { get; set; }

        public GraphPinDirection Direction { get; set; }

        public Color TypeColor { get; set; }
    }
}
