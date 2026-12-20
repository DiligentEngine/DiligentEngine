using System;
using System.Collections.Generic;
using Diligent.Fonts;

namespace Diligent.GUI;

// The glue that makes a StyleSheet live on a widget tree: it resolves each UIWidget against the
// sheet and the media context, applies the result, and by keeping the last applied style per
// widget drives CSS transitions when the next apply differs.
//
// THE PER-WIDGET CACHE LIVES HERE, NOT ON UIWIDGET, because it is this manager's record of what IT
// last applied; a widget styled by two managers would otherwise have one of them reading the
// other's work as the value to transition from.
//
// THE CACHES ARE KEYED BY THE NODE, WHERE THE BEEF KEYED BY ITS ADDRESS. That is the one real
// structural change in this file, and it removes machinery rather than adding it. A raw address
// may be reused by a later widget, so the Beef kept an Owner record per address (a serial, plus
// the widget's slot and generation in its GUI's element table) and checked it on every touch;
// IsOwn and Claim existed for that, and ApplyMotion began by asking whether the entries at this
// address were even its own. A reference cannot be reused, so Owner, KeyOf, IsOwn and Claim are
// all gone and that question cannot arise.
//
// THE SWEEP STAYS, for the other reason it existed: bounded growth. A dictionary keyed by node
// holds its widgets alive, so entries for destroyed widgets must still be dropped, and the handle
// that says whether a widget is gone is Element<Node>, which the port keeps for exactly this kind
// of identity question. The sweep runs once the table has doubled since the last one, so a GUI
// that keeps its widgets pays nothing.
//
// RE-APPLYING AFTER A STATE CHANGE IS WHAT RUNS A TRANSITION. Nothing here is driven by a clock;
// the clock belongs to the widget's StyleAnimation. This manager only notices that a property
// resolved to something new and hands the pair to that animation.
//
// WHAT A RESTYLE COSTS IS THE POINT OF MOST OF THIS FILE. ApplyTree re-resolves only what changed:
// the widgets a state, class, tag, id or parent change marked, with their subtrees or later
// siblings ONLY where a sheet actually reads that state through them, the children of a widget
// whose children were rearranged only where a sheet reads siblings, the children of one whose
// custom properties or text style changed, and everything after a new sheet, media or fonts. The
// comments on LearnRelations and RestylesBelow say what each of those guards cost before it was
// there.

/// The host's @font-face loader. See StyleManager.SetFontFaceLoader.
public delegate bool FontFaceLoader(ReadOnlySpan<char> face, ReadOnlySpan<char> source);

public partial class StyleManager
{
    /// The caches start sweeping once they hold more than this.
    private const int FirstSweep = 256;

    private readonly StyleSheet m_userAgent = new StyleSheet();
    private readonly StyleSheet m_sheet = new StyleSheet();
    private readonly List<SubtreeSheet> m_subtrees = [];

    /// The last applied style per widget, which is what a transition starts from.
    private readonly Dictionary<Node, ResolvedStyle> m_cache = [];

    /// The transitions and animations running on a widget.
    private readonly Dictionary<Node, StyleAnimation> m_animations = [];

    /// The @keyframes a widget has started, so one that ended is not started again while it is
    /// still named.
    private readonly Dictionary<Node, List<string>> m_startedAnimations = [];

    /// A weak handle per widget, for the sweep alone. See the file comment.
    private readonly Dictionary<Node, Element<Node>> m_live = [];

    /// The rules' media queries that carry features, asked again on a resize.
    private readonly List<MediaQuery> m_sizeQueries = [];

    /// Compounds reading siblings with a step below them: what such a child holds restyles too.
    private readonly List<StyleSelectorRule> m_siblingReadsAbove = [];

    private readonly List<AncestorStateRead> m_ancestorStateReads = [];

    /// The names above the widget ApplyTree's walk is at.
    private readonly AncestorFilter m_ancestors = new AncestorFilter();

    private MediaContext m_context = new MediaContext();
    private ResourceProvider? m_resources;
    private IFontService? m_fontService;
    private FontFaceLoader? m_fontFaceLoader;

    private bool m_fontFacesLoaded;
    private bool m_importsExpanded;
    private float m_rootFontSize = 16.0f;
    private int m_sweepAt = FirstSweep;

    /// The next ApplyTree restyles everything: a new sheet, media or fonts.
    private bool m_allDirty = true;

    private bool m_relationsKnown;

    /// A declaration in vw or vh, so a resize restyles everything.
    private bool m_sheetsReadViewport;

    /// The viewport's size changed with no sheet reading it.
    private bool m_viewportResized;

    /// States a rule reads through an ancestor: a change restyles the subtree.
    private uint m_ancestorStates;

    /// States a rule reads through an earlier sibling: a change restyles the later siblings.
    private uint m_siblingStates;

    private uint m_lastRestyleCount;

    /// Some rule reads siblings, so a rearrangement restyles them.
    private bool m_readsSiblings;

    /// Read through an ancestor in a nested selector, which no one widget can be told by: any
    /// widget's change restyles below it.
    private uint m_unplacedAncestorStates;

    /// Inside ApplyTree's walk, where the ancestor filter is this widget's. A widget styled any
    /// other way has no filter.
    private bool m_filtering;

    public StyleManager()
    {
    }

    /// A manager styling by a copy of `sheet`.
    public StyleManager(StyleSheet sheet) => m_sheet.Set(sheet);

    /// The GUI's sheet, which is the author origin: over the user agent's, under a subtree's and
    /// inline. Setting it takes a copy, and every widget restyles, which is what makes hot reload
    /// work.
    public StyleSheet StyleSheet
    {
        get => m_sheet;
        set
        {
            m_sheet.Set(value);
            ClearCache();
            m_allDirty = true;
            m_relationsKnown = false;
            m_fontFacesLoaded = false;
            m_importsExpanded = false;
        }
    }

    /// The user agent's sheet, the lowest origin: the built-in theme, which every rule of the
    /// GUI's own sheets overrides. Setting it takes a copy.
    public StyleSheet UserAgentSheet
    {
        get => m_userAgent;
        set
        {
            m_userAgent.Set(value);
            ClearCache();
            m_allDirty = true;
            m_relationsKnown = false;
            m_fontFacesLoaded = false;

            // Its sprites too, as the author sheet's.
            m_importsExpanded = false;
        }
    }

    public MediaContext MediaContext
    {
        get => m_context;
        set
        {
            if (value == m_context)
            {
                // Unchanged, and a host may set it every frame.
                return;
            }

            MediaContext before = m_context;
            m_context = value;

            // THE VIEWPORT'S SIZE ALONE RESTYLES EVERYTHING ONLY WHERE A SHEET READS IT, through
            // vw or vh or a size query that now answers differently; otherwise only the widgets
            // whose own inline style reads it. A window dragged to a new size sets this every
            // frame of the drag, so the cheap path matters. The input kind alone, as when a mouse
            // is bumped while a pad plays, restyles only where a query answers differently.
            MediaContext moved = before;
            moved.Width = value.Width;
            moved.Height = value.Height;
            moved.Input = value.Input;
            if ((moved == value) && m_importsExpanded)
            {
                if (!m_relationsKnown)
                {
                    LearnRelations();
                }

                bool resized = (before.Width != value.Width) || (before.Height != value.Height);
                bool flips = resized && m_sheetsReadViewport;
                for (int i = 0; !flips && (i < m_sizeQueries.Count); i++)
                {
                    flips = m_sizeQueries[i].Evaluate(before) != m_sizeQueries[i].Evaluate(value);
                }

                if (!flips)
                {
                    m_viewportResized = m_viewportResized || resized;
                    return;
                }
            }

            m_allDirty = true;
        }
    }

    /// The root font size CSS `rem` measures by.
    public float RootFontSize
    {
        get => m_rootFontSize;
        set
        {
            m_allDirty = m_allDirty || (value != m_rootFontSize);
            m_rootFontSize = value;
        }
    }

    /// Loads the background-image assets a sheet names; not owned. Null skips background-image.
    public ResourceProvider? ResourceProvider
    {
        get => m_resources;
        set
        {
            m_allDirty = m_allDirty || (value != m_resources);
            m_importsExpanded = m_importsExpanded && (value == m_resources);
            m_resources = value;
        }
    }

    /// Resolves font-family and font-size in the sheet; not owned. Null skips font-family.
    public IFontService? FontService
    {
        get => m_fontService;
        set
        {
            m_allDirty = m_allDirty || (value != m_fontService);

            // A new service lacks the faces.
            m_fontFacesLoaded = m_fontFacesLoaded && (value == m_fontService);
            m_fontService = value;
        }
    }

    /// How many widgets the last ApplyTree restyled; none in a frame where nothing changed.
    public uint LastRestyleCount => m_lastRestyleCount;

    /// How many widgets it keeps a style for; a destroyed one's goes at the next sweep.
    public int CachedWidgetCount => m_cache.Count;

    /// A sheet, copied, for `root` and what is under it alone, as a page's own `.css`: over the
    /// GUI's sheet, under inline, and a subtree inside another's outranks it. The root must be in
    /// a GUI, being held weakly; false when it is in none.
    public bool SetSubtreeSheet(Node root, StyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(root);

        Element<Node> handle = new Element<Node>(root);
        if (handle.Get() == null)
        {
            return false;
        }

        RemoveSubtreeSheet(root);

        SubtreeSheet subtree = new SubtreeSheet { Root = handle };
        subtree.Sheet.Set(sheet);
        m_subtrees.Add(subtree);

        root.MarkStyleDirty(true);
        m_relationsKnown = false;

        // A page's sheet may name faces of its own.
        m_fontFacesLoaded = false;
        return true;
    }

    public void RemoveSubtreeSheet(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);

        for (int i = 0; i < m_subtrees.Count; i++)
        {
            if (ReferenceEquals(RootOf(m_subtrees[i]), root))
            {
                m_subtrees.RemoveAt(i);
                root.MarkStyleDirty(true);
                m_relationsKnown = false;
                return;
            }
        }
    }

    /// Loads a sheet's @font-face: the host puts the file at `source`, a path as the sheet wrote
    /// it, into its font service under `face`, the name the face is chosen by, and says whether it
    /// did. Each face is asked for once per sheet, before the restyle that may draw in it, and one
    /// the service already has is not asked for. Null skips @font-face.
    public void SetFontFaceLoader(FontFaceLoader? loader)
    {
        m_fontFaceLoader = loader;
        m_fontFacesLoaded = false;
        m_allDirty = true;
    }

    /// Drops what it keeps for every widget gone from its GUI, NOW rather than at the next sweep:
    /// a host that has just let go of widgets whose callbacks hold something that must go too
    /// (the editor's menus after a plugin's code unloads) cannot wait for the table to double.
    public void ForgetGone() => SweepGone();

    /// Drops what it keeps for `widget`.
    public void Forget(Node widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        ForgetKey(widget);
    }

    public void Clear()
    {
        ClearCache();
        foreach (StyleAnimation a in m_animations.Values)
        {
            a.Stop();
        }

        m_animations.Clear();
        m_startedAnimations.Clear();
        m_live.Clear();
    }

    private static Node? RootOf(SubtreeSheet s) => s.Root?.Get();

    private void ClearCache() => m_cache.Clear();

    private ResolvedStyle? CachedStyle(Node node) =>
        m_cache.TryGetValue(node, out ResolvedStyle? style) ? style : null;

    private StyleAnimation? AnimationOf(Node node) =>
        m_animations.TryGetValue(node, out StyleAnimation? animation) ? animation : null;

    private void RemoveAnimation(Node node) => m_animations.Remove(node);

    private void ForgetKey(Node node)
    {
        m_cache.Remove(node);
        RemoveAnimation(node);
        m_startedAnimations.Remove(node);
        m_live.Remove(node);
    }

    /// Notes that this manager keeps entries for `widget`, so the sweep can find it once gone.
    /// Where the Beef's Claim had to drop a previous widget's entries at the same address, a
    /// reference cannot be reused and there is nothing to drop.
    private void Note(Node widget)
    {
        if (!m_live.ContainsKey(widget))
        {
            m_live[widget] = new Element<Node>(widget);
        }
    }

    /// Drops the entries of every widget gone since, once the caches have doubled since the last
    /// sweep. See the file comment.
    private void SweepGone()
    {
        List<Node> gone = [];
        foreach (KeyValuePair<Node, Element<Node>> entry in m_live)
        {
            if (entry.Value.Get() == null)
            {
                gone.Add(entry.Key);
            }
        }

        foreach (Node node in gone)
        {
            ForgetKey(node);
        }

        m_sweepAt = Diligent.Core.Math.Max(FirstSweep, m_live.Count * 2);
    }
}
