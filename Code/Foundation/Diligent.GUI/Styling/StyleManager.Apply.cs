using System;
using System.Collections.Generic;
using Diligent.Profiling;
using System.Diagnostics;

namespace Diligent.GUI;

// The restyle pass: which widgets it visits, and what applying one does.
//
// A CLEAN SUBTREE IS NOT VISITED AT ALL. Everything in Visit exists to answer, as cheaply as
// possible, whether a node or anything under it can have changed. The marks come from the widgets
// themselves; this file decides how far each one reaches.
//
// A STATE READ THROUGH AN ANCESTOR REACHES THE SUBTREE, BUT ONLY WHERE A RULE READS IT THAT WAY. A
// hover moves through every ancestor of the pointer, so restyling each one's subtree for any
// rule's ancestor hover restyled whole pages at every mouse move; RestylesBelow asks whether a
// rule could read that state through THIS node.
//
// A REARRANGEMENT RESTYLES THE CHILDREN, NOT THEIR SUBTREES, unless a rule reads siblings through
// a compound with a step below it. Restyling every child's subtree made each popup or tooltip
// joining the root restyle the whole page, which measured a second in Debug.
//
// CUSTOM PROPERTIES AND THE TEXT STYLE PROPAGATE DOWNWARD, so a widget whose own apply changed
// either forces its children. Both inherit, and a child's cascade already read the parent's, so
// nothing else would mark them.
//
// PARENTS ARE STYLED BEFORE CHILDREN, which is what makes inheritance work in one pass: the
// nearest styled ancestor's cached style is current by the time a child reads it for the custom
// properties it does not set.
//
// A TRANSITION STARTS FROM WHAT SHOWS NOW, not from the cached value, which is why a retarget asks
// the running animation for the value its track is at. Reading the cache instead would make an
// interrupted transition jump back to where the last one started.
//
// A PROPERTY SET NOW AND BY NO RULE BEFORE TRANSITIONS FROM ITS INITIAL VALUE, and one no rule
// sets any more transitions BACK to that initial value rather than snapping. Both are what CSS's
// computed value did, and both are skipped for an inherited property, whose unset value is its
// parent's rather than the table's.
//
// AN ENTRANCE'S FIRST STYLE MOVES FROM NOTHING, because it IS where the entrance starts; taking
// the cache as its start would transition the widget in from whatever it looked like before.
//
// A KEYFRAME ANIMATION IS STARTED ONCE WHILE IT IS NAMED. One that has ended stays ended, which is
// what the started list remembers; dropping the name and setting it again restarts it.
//
// A PART INHERITS FROM ITS WIDGET, as CSS's pseudo-elements do, so a theme's custom properties and
// currentColor reach it; that is why the widget's own resolved style is passed as the part's
// inherited style.
//
// LEAVING IS SETTLED HERE, NOT IN THE ANIMATION, when nothing the sheet started will end. The
// widget is told at the GUI's next drain rather than inside this walk, since finishing a leave
// removes it from its parent and the walk is iterating that parent's children.

public partial class StyleManager
{
    /// Resolves and applies one widget. A property that changed and has a `transition` moves from
    /// the value showing toward its new one, an `animation` runs its @keyframes, both through the
    /// widget's StyleAnimation on its GUI's clock; otherwise the style applies at once.
    public void ApplyTo(UIWidget widget)
    {
        // The walk's filter is not this widget's ancestors.
        bool filtering = m_filtering;
        m_filtering = false;
        ApplyOne(widget);
        m_filtering = filtering;
    }

    /// Restyles what changed in the subtree. See the file comment.
    public void ApplyTree(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);

        using (ProfileScopeToken scope = GlobalProfiler.ProfileScope("GUI.Style"))
        {
            Stopwatch watch = Stopwatch.StartNew();
            m_lastRestyleCount = 0;

            if (!m_relationsKnown)
            {
                LearnRelations();
            }

            if (!m_importsExpanded)
            {
                ExpandImports();
            }

            if (!m_fontFacesLoaded)
            {
                LoadFontFaces();
            }

            bool all = m_allDirty;
            m_allDirty = false;
            if (m_viewportResized && !all)
            {
                MarkViewportReaders(root);
            }

            m_viewportResized = false;

            // The names above what is styled, from the walk's start up, pushed on the way down.
            m_ancestors.Clear();
            for (Node? n = root.Parent; n != null; n = n.Parent)
            {
                if (n is UIWidget w)
                {
                    m_ancestors.Push(w);
                }
            }

            // A node leaving this tree waits for its exit.
            root.RootNode?.NoteStylePass();

            m_filtering = true;
            Visit(root, all, false);
            m_filtering = false;

            if (m_live.Count > m_sweepAt)
            {
                SweepGone();
            }

            // A focus asked for before the sheet showed its node.
            root.RootNode?.OnStylePassEnded();

            FrameStats? stats = root.FrameStats;
            if (stats != null)
            {
                stats.StyleMs += watch.Elapsed.TotalMilliseconds;
                stats.Restyled += m_lastRestyleCount;
            }
        }
    }

    /// Styles a subtree that has just joined the tree, for an owner that must measure it before
    /// the frame's own style pass reaches it, as a popup does when it opens. What that pass must
    /// still see is left pending: a restyle of everything and a viewport resize, which ApplyTree
    /// consumes and which would otherwise never reach the rest of the tree.
    public void ApplyNewSubtree(Node node)
    {
        bool all = m_allDirty;
        bool resized = m_viewportResized;
        ApplyTree(node);
        m_allDirty = m_allDirty || all;
        m_viewportResized = m_viewportResized || resized;
    }

    private static bool SameCustomProperties(ResolvedStyle a, ResolvedStyle b) =>
        ResolvedStyle.SameCustomProperties(a, b);

    private void Visit(Node node, bool forceSubtree, bool forceSelf)
    {
        // A state a rule reads through this node, as an ancestor's or an earlier sibling's,
        // restyles what it reaches; any other state change restyles the node alone.
        uint states = node.ChangedStyleStates;
        if ((states & m_siblingStates) != 0)
        {
            Node? parent = node.Parent;
            if (parent != null)
            {
                for (int i = parent.GetChildIndex(node) + 1; i < parent.ChildCount; i++)
                {
                    parent.GetChildAt(i)?.MarkStyleDirty(true);
                }
            }
        }

        bool self = forceSubtree || forceSelf || node.IsStyleDirty;
        bool subtree = forceSubtree || node.IsStyleSubtreeDirty || RestylesBelow(node, states);

        // Its children came, went or moved. See the file comment.
        bool rearranged = m_readsSiblings && node.ChildrenArrangementChanged;
        bool descend = subtree || rearranged || node.HasStyleDirtyDescendant;
        bool moved = node.IsStyleMotionDirty;
        node.ClearStyleDirty();

        bool customsChanged = false;
        UIWidget? widget = node as UIWidget;
        if (self)
        {
            if (widget != null)
            {
                customsChanged = ApplyOne(widget);
                m_lastRestyleCount++;
            }
        }
        else if (moved && (widget != null))
        {
            ApplyMotion(widget);
        }

        // Applying it may have marked what it holds, as a direction it now runs in does.
        descend = descend || node.HasStyleDirtyDescendant;
        if (!descend && !customsChanged)
        {
            return;
        }

        if (widget != null)
        {
            m_ancestors.Push(widget);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Visit(child, subtree || (rearranged && HoldsSiblingReads(child)),
                    customsChanged || rearranged);
            }
        }

        if (widget != null)
        {
            m_ancestors.Pop();
        }
    }

    /// Whether a change of `states` on `node` can change what matches below it. See the file
    /// comment on the hover that restyled whole pages.
    private bool RestylesBelow(Node node, uint states)
    {
        if ((states & m_ancestorStates) == 0)
        {
            return false;
        }

        // A selector matches widgets and walks through widget ancestors only, so a node that is not
        // one (the root, which every click makes :active) changes no match below it.
        if (node is not UIWidget widget)
        {
            return false;
        }

        if ((states & m_unplacedAncestorStates) != 0)
        {
            return true;
        }

        foreach (AncestorStateRead read in m_ancestorStateReads)
        {
            if (((read.States & states) != 0) && read.Compound.MatchesIdentity(widget))
            {
                return true;
            }
        }

        return false;
    }

    /// Whether a rearrangement of `child`'s siblings can change what matches INSIDE it: a rule
    /// reads siblings in a compound `child` could match, with a step below it.
    private bool HoldsSiblingReads(Node child)
    {
        if (child is not UIWidget widget)
        {
            return m_siblingReadsAbove.Count != 0;
        }

        foreach (StyleSelectorRule compound in m_siblingReadsAbove)
        {
            if (compound.MatchesIdentity(widget))
            {
                return true;
            }
        }

        return false;
    }

    /// What applying `resolved` to `widget` needs: the lengths, the resources and the fonts.
    private StyleApplyContext ApplyContextFor(UIWidget widget, ResolvedStyle resolved)
    {
        StyleApplyContext context = new StyleApplyContext
        {
            Resources = m_resources,
            FontService = m_fontService,
        };

        LengthContext lengths = context.Lengths;
        lengths.RootFontSize = m_rootFontSize;
        lengths.ViewportWidth = m_context.Width;
        lengths.ViewportHeight = m_context.Height;

        // THE ELEMENT'S FONT SIZE is what its `em` lengths measure by: its own font-size resolved
        // against its PARENT's, since em and percentages are of the parent's and rem of the
        // root's, else the parent's as it inherits.
        float parentSize = ((widget.Parent is UINode parentNode)
            && (parentNode.GetTextStyle().FontSize > 0.0f))
            ? parentNode.GetTextStyle().FontSize
            : m_rootFontSize;

        LengthContext parentLengths = lengths;
        parentLengths.ElementFontSize = parentSize;

        string fontSize = resolved.Get("font-size", "");
        lengths.ElementFontSize = (fontSize.Length != 0)
            ? CSSValues.ResolveLength(fontSize, parentLengths, parentSize) ?? parentSize
            : parentSize;

        context.Lengths = lengths;
        return context;
    }

    /// A tween moved and nothing else changed: the style it has, with the animated layer over it,
    /// applied again, through its transitions and animations when they run.
    private void ApplyMotion(UIWidget widget)
    {
        StyleAnimation? running = AnimationOf(widget);
        if ((running != null) && !running.IsDone)
        {
            running.ApplyNow();
            return;
        }

        ResolvedStyle? cached = CachedStyle(widget);
        if (cached == null)
        {
            ApplyOne(widget);
            return;
        }

        ResolvedStyle effective = new ResolvedStyle();
        effective.Set(cached);

        StyleApplyContext context = ApplyContextFor(widget, effective);
        StyleInterpolationContext lengths = new StyleInterpolationContext
        {
            Lengths = context.Lengths,
            BoxSize = widget.Size,
        };

        StyleMotion.OverlayMotion(widget, effective, lengths);
        StyleApplier.ApplyStyle(widget, effective, context.Resources, context.FontService,
            context.Lengths);
    }

    /// Restyles one widget; whether its custom properties or text style changed, so that its
    /// children restyle too, as they inherit them.
    private bool ApplyOne(UIWidget widget)
    {
        Note(widget);

        // Custom properties inherit: the nearest styled ancestor's resolved style gives those
        // this widget does not set. ApplyTree styles parents first, so theirs are current.
        ResolvedStyle? inherited = null;
        for (Node? ancestor = widget.Parent; (ancestor != null) && (inherited == null);
            ancestor = ancestor.Parent)
        {
            inherited = CachedStyle(ancestor);
        }

        List<StyleSheet> subtrees = [];
        SubtreeSheetsOver(widget, subtrees);

        // The cache's, at the end.
        ResolvedStyle resolved = new ResolvedStyle();
        ResolveFor(widget, subtrees, default, inherited, 0, resolved);
        resolved.SettleKeywords(inherited);

        UINode.TextStyle textBefore = new UINode.TextStyle();
        textBefore.Set(widget.GetTextStyle());

        StyleApplyContext context = ApplyContextFor(widget, resolved);

        // The animation this restyle drives.
        StyleAnimation? animation = null;
        StyleAnimation? running = AnimationOf(widget);
        if (running != null)
        {
            if (running.IsDone)
            {
                RemoveAnimation(widget);
            }
            else
            {
                animation = running;
            }
        }

        bool created = false;

        // Transitions: each property that changed since the last apply and a `transition` entry
        // covers, from what shows now. See the file comment on the entrance.
        bool entranceStart = widget.TakeEntranceStart();
        ResolvedStyle? previous = entranceStart ? null : CachedStyle(widget);
        if (previous != null)
        {
            List<TransitionSpec> transitions = [];
            Motion.ComposeTransitions(resolved.Get("transition-property"),
                resolved.Get("transition-duration"), resolved.Get("transition-timing-function"),
                resolved.Get("transition-delay"), transitions);

            if (transitions.Count != 0)
            {
                StartTransitions(transitions, previous);
            }
        }

        // Keyframe animations: start those newly named, stop those no longer named. See the file
        // comment on starting once.
        List<AnimationSpec> animations = [];
        Motion.ComposeAnimations(resolved.Get("animation-name"),
            resolved.Get("animation-duration"), resolved.Get("animation-timing-function"),
            resolved.Get("animation-delay"), resolved.Get("animation-iteration-count"),
            resolved.Get("animation-direction"), resolved.Get("animation-fill-mode"),
            resolved.Get("animation-play-state"), animations);

        if (!m_startedAnimations.TryGetValue(widget, out List<string>? started))
        {
            started = [];
            m_startedAnimations[widget] = started;
        }

        for (int i = 0; i < started.Count;)
        {
            bool named = false;
            foreach (AnimationSpec spec in animations)
            {
                named = named || string.Equals(spec.Name, started[i], StringComparison.Ordinal);
            }

            if (named)
            {
                i++;
                continue;
            }

            animation?.StopKeyframes(started[i]);
            started.RemoveAt(i);
        }

        foreach (AnimationSpec spec in animations)
        {
            bool already = false;
            foreach (string name in started)
            {
                already = already || string.Equals(name, spec.Name, StringComparison.Ordinal);
            }

            if (already && (animation != null))
            {
                animation.SetPaused(spec.Name, spec.Paused);
            }

            Keyframes? keyframes = FindKeyframes(subtrees, spec.Name);
            if (already || (keyframes == null))
            {
                continue;
            }

            if (Ensure())
            {
                animation!.SetTargetStyle(resolved, context);
                animation.StartKeyframes(spec, keyframes);
                started.Add(spec.Name);
            }
        }

        if ((animation != null) && (animation.TrackCount > 0))
        {
            animation.SetTargetStyle(resolved, context);
            if (created)
            {
                m_animations[widget] = animation;

                // Start applies it now.
                widget.RunAction(animation);
            }
            else
            {
                animation.ApplyNow();
            }
        }
        else if (animation != null)
        {
            // Nothing moves any more: the target, with what the stopped tracks moved returned to
            // it, or to its initial value.
            animation.SetTargetStyle(resolved, context);
            animation.ApplyNow();
            animation.Stop();
            RemoveAnimation(widget);
        }
        else if (widget.HasMotion)
        {
            // Tweens over it; the cache keeps the cascade alone.
            ResolvedStyle effective = new ResolvedStyle();
            effective.Set(resolved);

            StyleInterpolationContext lengths = new StyleInterpolationContext
            {
                Lengths = context.Lengths,
                BoxSize = widget.Size,
            };

            StyleMotion.OverlayMotion(widget, effective, lengths);
            StyleApplier.ApplyStyle(widget, effective, context.Resources, context.FontService,
                context.Lengths);
        }
        else
        {
            StyleApplier.ApplyStyle(widget, resolved, context.Resources, context.FontService,
                context.Lengths);
        }

        // Leaving, with nothing the sheet started that will end: it goes. See the file comment.
        if (widget.WatchesMotion
            && !((animation != null) && !animation.IsDone && animation.WaitsForEnd))
        {
            widget.MotionSettled();
        }

        ResolvedStyle? cachedBefore = CachedStyle(widget);

        // Its children restyle when what they inherit changed. See the file comment.
        bool customsChanged = (cachedBefore == null)
            || !SameCustomProperties(cachedBefore, resolved)
            || !textBefore.Equals(widget.GetTextStyle());

        m_cache[widget] = resolved;

        // Pseudo-element parts: resolve and apply each part the widget declares.
        List<string> parts = [];
        widget.CollectStyleParts(parts);
        if (widget.IsScrollContainer)
        {
            // Any node that scrolls has its bars' parts.
            parts.Add("scrollbar");
            parts.Add("scrollbar-thumb");
        }

        // A part inherits from its widget. See the file comment.
        ResolvedStyle partStyle = new ResolvedStyle();
        foreach (string part in parts)
        {
            ResolveFor(widget, subtrees, part, resolved, widget.GetPartStates(part), partStyle);
            StyleApplier.ApplyPartStyle(widget, part, partStyle, context.Resources,
                context.Lengths);
        }

        return customsChanged;

        // The animation, made on demand: a widget with no action manager cannot run one.
        bool Ensure()
        {
            if ((animation == null) && (widget.ActionManager != null))
            {
                animation = new StyleAnimation(widget);
                animation.SetTargetStyle(resolved, context);
                created = true;
            }

            return animation != null;
        }

        // A transition for each property that changed between `prior`, the style applied last, and
        // `resolved`, and that an entry covers: its own name, or `all` for the transitionable
        // ones, the last entry naming a property winning.
        void StartTransitions(List<TransitionSpec> transitions, ResolvedStyle prior)
        {
            StyleValue initial = new StyleValue();
            StyleValue from = new StyleValue();

            foreach (ResolvedProperty p in resolved.Properties)
            {
                string name = p.Name;
                if (ResolvedStyle.IsCustomProperty(name) || (p.Typed.Kind == StyleValueKind.None))
                {
                    continue;
                }

                TransitionSpec? spec = SpecFor(name);
                if ((spec == null) || (spec.Duration <= 0.0f))
                {
                    continue;
                }

                StyleValue? beforeValue = prior.Value(name);
                if (beforeValue == null)
                {
                    // SET NOW AND BY NO RULE BEFORE, as a toast's `:leaving { opacity: 0 }` over a
                    // rule that never set it: from its initial value, as CSS's computed value was.
                    // An inherited one took its parent's, which is not this.
                    StylePropertySpec? property = StyleProperties.FindStyleProperty(name);
                    if ((property == null) || property.Value.Inherited)
                    {
                        continue;
                    }

                    ReadOnlySpan<char> text = (property.Value.Initial != null)
                        ? property.Value.Initial
                        : ((property.Value.Grammar == StyleGrammar.Transforms) ? "none" : default);

                    if ((text.Length == 0)
                        || text.Equals(p.Value, StringComparison.Ordinal)
                        || !StyleProperties.ParseStyleValue(property.Value.Grammar, text, initial))
                    {
                        // No initial value, or no change from it.
                        continue;
                    }

                    beforeValue = initial;
                }
                else if (string.Equals(prior.Get(name), p.Value, StringComparison.Ordinal))
                {
                    continue;
                }

                from.Set(beforeValue);

                // Retarget from where a running track is. See the file comment.
                animation?.TrackValue(name, from);

                if (Ensure())
                {
                    animation!.StartTransition(name, from, p.Typed, spec);
                }
            }

            // A PROPERTY NO RULE SETS ANY MORE goes back to its initial value, transitioned there
            // as CSS does rather than snapped. Inherited ones take their parent's, not this.
            StyleValue to = new StyleValue();
            foreach (ResolvedProperty p in prior.Properties)
            {
                string name = p.Name;
                if (ResolvedStyle.IsCustomProperty(name)
                    || (p.Typed.Kind == StyleValueKind.None)
                    || (resolved.Value(name) != null))
                {
                    continue;
                }

                StylePropertySpec? property = StyleProperties.FindStyleProperty(name);
                if ((property == null) || property.Value.Inherited)
                {
                    continue;
                }

                ReadOnlySpan<char> initialText = (property.Value.Initial != null)
                    ? property.Value.Initial
                    : ((property.Value.Grammar == StyleGrammar.Transforms) ? "none" : default);

                if ((initialText.Length == 0)
                    || !StyleProperties.ParseStyleValue(property.Value.Grammar, initialText, to))
                {
                    continue;
                }

                TransitionSpec? spec = SpecFor(name);
                if ((spec == null) || (spec.Duration <= 0.0f))
                {
                    continue;
                }

                from.Set(p.Typed);
                animation?.TrackValue(name, from);
                if (Ensure())
                {
                    animation!.StartTransition(name, from, to, spec);
                }
            }

            TransitionSpec? SpecFor(ReadOnlySpan<char> name)
            {
                TransitionSpec? found = null;
                foreach (TransitionSpec t in transitions)
                {
                    if (name.Equals(t.Property, StringComparison.Ordinal)
                        || (string.Equals(t.Property, "all", StringComparison.Ordinal)
                            && StyleMotion.IsTransitionable(name)))
                    {
                        found = t;
                    }
                }

                return found;
            }
        }
    }
}
