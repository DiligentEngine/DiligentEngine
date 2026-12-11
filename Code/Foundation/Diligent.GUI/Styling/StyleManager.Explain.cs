using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// Why a widget looks the way it does: every property something sets on it, each with its value and
// where that value came from.
//
// THIS IS THE INSPECTOR'S PATH, AND IT IS ALLOWED TO BE SLOW. ExplainProperty asks for one
// property by building every explanation and picking it out, which a frame could never afford and
// which keeps one answer to "where does a value come from" rather than two that could disagree.
//
// THREE SOURCES ARE GATHERED, IN THIS ORDER, because each can hide the next. The cascade's
// longhands come first, with every declaration that set them and the winner first. Then what code
// pinned, since a pinned slot means the sheet leaves it alone and its declarations are all
// overridden. Then the inherited properties that no rule here sets at all, which have no
// declaration on this widget and would otherwise be invisible.
//
// A PINNED PROPERTY IS REPORTED AS Code EVEN WHERE DECLARATIONS EXIST, which is the point: the
// inspector should say that the sheet's rules are being ignored rather than show a value the widget
// does not have.
//
// THE VALUE COMES FROM THE CACHE WHERE THERE IS ONE, and from the winning declaration otherwise. A
// cached style is what was really applied, so it reflects the var() substitution and the keyword
// settling that the declaration's text does not.
//
// EDITING GOES THROUGH THE SHEET THAT OWNS THE RULE, found by asking each sheet for a mutable
// handle on it. The rule is only ever COMPARED, so one from a sheet that has since been replaced
// is safe to pass and simply reports false.
//
// A LONGHAND SET IN A RULE WRITTEN WITH ITS SHORTHAND LANDS AFTER IT in that rule, so it wins for
// that side alone, which is what an inspector editing one side of a margin needs.

public partial class StyleManager
{
    /// Every property something sets on `widget`, each with its value and where it came from,
    /// added to `outExplanations`. See the file comment on the three sources.
    public void ExplainStyle(UIWidget widget, List<StyleExplanation> outExplanations)
    {
        ArgumentNullException.ThrowIfNull(widget);
        ArgumentNullException.ThrowIfNull(outExplanations);

        List<StyleSheet> subtrees = [];
        SubtreeSheetsOver(widget, subtrees);

        List<StyleRuleMatch> matches = [];
        Collect(widget, subtrees, default, 0, null, matches);

        List<LonghandTrace> traces = [];
        StyleSheet.Trace(matches, widget.InlineStyleSpan, traces);

        foreach (LonghandTrace trace in traces)
        {
            outExplanations.Add(Explain(widget, trace.Name, trace, subtrees));
        }

        // What code pinned: the sheet leaves it be, so it is reported even where rules set it.
        for (uint slot = 0; slot < (uint)StyleSlot.SlotCount; slot++)
        {
            string name = StyleSlots.StyleSlotProperty((StyleSlot)slot);
            if (widget.IsStylePinned((StyleSlot)slot) && !Listed(name))
            {
                outExplanations.Add(Explain(widget, name, null, subtrees));
            }
        }

        // The inherited properties no rule here sets, which have no declaration on this widget.
        foreach (StylePropertySpec spec in StyleProperties.AllStyleProperties())
        {
            string name = spec.Name;
            if (spec.Inherited && !Listed(name) && (InheritedFrom(widget, name) != null))
            {
                outExplanations.Add(Explain(widget, name, null, subtrees));
            }
        }

        bool Listed(ReadOnlySpan<char> name)
        {
            foreach (StyleExplanation e in outExplanations)
            {
                if (name.Equals(e.Property, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// One property of `widget`, as ExplainStyle gives it, into `outExplanation`. Its own value
    /// when nothing sets it.
    public void ExplainProperty(UIWidget widget, ReadOnlySpan<char> property,
        StyleExplanation outExplanation)
    {
        ArgumentNullException.ThrowIfNull(outExplanation);

        List<StyleExplanation> all = [];
        ExplainStyle(widget, all);

        foreach (StyleExplanation e in all)
        {
            if (property.Equals(e.Property, StringComparison.Ordinal))
            {
                outExplanation.Set(e);
                return;
            }
        }

        // Nothing sets it: the node's own value.
        outExplanation.Clear();
        outExplanation.Property = property.ToString();
    }

    /// Sets `property` to `value` in `rule`, one of its sheets', as an inspector edits a rule:
    /// every node it matches restyles. See the file comment.
    public bool EditDeclaration(StyleRule rule, ReadOnlySpan<char> property,
        ReadOnlySpan<char> value)
    {
        StyleRule? editable = m_userAgent.MutableRule(rule) ?? m_sheet.MutableRule(rule);
        for (int i = 0; (editable == null) && (i < m_subtrees.Count); i++)
        {
            editable = m_subtrees[i].Sheet.MutableRule(rule);
        }

        if (editable == null)
        {
            return false;
        }

        editable.SetProperty(property, value);
        m_allDirty = true;
        return true;
    }

    /// The nearest ancestor whose cascade set `property`.
    private UIWidget? InheritedFrom(UIWidget widget, ReadOnlySpan<char> property)
    {
        for (Node? n = widget.Parent; n != null; n = n.Parent)
        {
            ResolvedStyle? style = CachedStyle(n);
            if ((style != null) && style.Has(property))
            {
                return n as UIWidget;
            }
        }

        return null;
    }

    private StyleExplanation Explain(UIWidget widget, ReadOnlySpan<char> property,
        LonghandTrace? trace, List<StyleSheet> subtrees)
    {
        StyleExplanation e = new StyleExplanation { Property = property.ToString() };

        if (trace != null)
        {
            foreach (DeclarationTrace d in trace.Declarations)
            {
                StyleDeclarationSource source = new StyleDeclarationSource
                {
                    Value = d.Value,
                    Important = d.Important,
                };

                if (d.Rule == null)
                {
                    source.Sheet = "inline";
                    source.Inline = true;
                }
                else
                {
                    source.Rule = d.Rule;
                    source.Sheet = SheetAt(d.Origin, subtrees).Name;
                    source.Line = d.Rule.Line;
                    source.Selector = d.Rule.SelectorText;
                }

                e.Declarations.Add(source);
            }
        }

        bool pinned = false;
        for (uint slot = 0; slot < (uint)StyleSlot.SlotCount; slot++)
        {
            if (property.Equals(StyleSlots.StyleSlotProperty((StyleSlot)slot),
                StringComparison.Ordinal))
            {
                pinned = widget.IsStylePinned((StyleSlot)slot);
            }
        }

        if (pinned)
        {
            // See the file comment: reported as Code even where declarations exist.
            e.Origin = StyleOrigin.Code;
        }
        else if (e.Declarations.Count != 0)
        {
            e.Origin = e.Declarations[0].Inline ? StyleOrigin.Inline : StyleOrigin.Sheet;

            // The cache is what was really applied. See the file comment.
            ResolvedStyle? style = CachedStyle(widget);
            e.Value = ((style != null) && style.Has(property))
                ? style.Get(property)
                : e.Declarations[0].Value;
        }
        else
        {
            StylePropertySpec? spec = StyleProperties.FindStyleProperty(property);
            if ((spec != null) && spec.Value.Inherited)
            {
                UIWidget? from = InheritedFrom(widget, property);
                if (from != null)
                {
                    e.Origin = StyleOrigin.Inherited;
                    e.InheritedFrom = from;
                    e.Value = CachedStyle(from)!.Get(property);
                }
            }
        }

        StyleAnimation? animation = AnimationOf(widget);
        if (animation != null)
        {
            StyleValue now = new StyleValue();
            e.Animated = animation.TrackValue(property, now);
        }

        return e;
    }
}
