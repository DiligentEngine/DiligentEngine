using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// Which sheets a widget is styled by, what the sheets say about each other, and the at-rules that
// must be settled before the first restyle.
//
// THE ORIGINS ARE AN ORDER, AND THE ORDER IS THE SHEETS' OWN: the user agent's at 0, the GUI's at
// 1, then each subtree's from 2 outward, so a subtree inside another outranks it. StyleRuleMatch
// carries that number and the cascade sorts by it before specificity, which is what lets a page's
// own `.css` override the theme however specific the theme's rule was.
//
// SUBTREE SHEETS ARE GATHERED INNERMOST FIRST AND THEN REVERSED, because the walk goes up from the
// widget and the cascade needs them outermost first. Reversing a short list beats walking down
// from the root for every widget.
//
// AN @import GOES IN FRONT OF WHAT IMPORTED IT, and its own imports in front of that, since an
// import comes first in source order. The expansion walks the list backwards so each imported
// sheet lands ahead of the ones already placed, and a chain that comes back to a sheet stops
// there rather than recursing for ever.
//
// IMPORTS ARE EXPANDED ONCE PER SHEET, not once per restyle, and a new sheet expands again, which
// is what makes hot reload pick up a changed import.
//
// SPRITES ARE RESOLVED AFTER THE IMPORTS, because an imported sheet may be what declares the
// @spritesheet a rule's url() names.
//
// A FACE IS ASKED FOR UNDER THE NAME IT IS CHOSEN BY, which is the family plus its weight's suffix
// plus " Italic", not under the family alone; that is the name a later `font-family` lookup will
// use. One the service already has is not asked for, so a host that bundles a face pays nothing.
//
// LEARNRELATIONS IS WHAT MAKES THE CHEAP MARKS POSSIBLE. It asks the sheets, once, which states
// any rule reads through an ancestor or an earlier sibling, whether any rule reads siblings at
// all, whether any declaration reads the viewport, and which media queries carry features. Every
// guard in the restyle pass reads one of those answers; without them each would have to assume the
// worst and restyle the subtree.
//
// A COMPOUND READ THROUGH A NESTED SELECTOR CANNOT BE PLACED, so its states go in
// m_unplacedAncestorStates and any widget's change in them restyles below it. That is the one case
// the filter cannot narrow, and it is kept separate so it does not spoil the narrow cases.

public partial class StyleManager
{
    /// The subtree sheets whose root is `widget` or holds it, the outermost first, added to
    /// `outSheets`, borrowed. See the file comment on the reversal.
    private void SubtreeSheetsOver(Node widget, List<StyleSheet> outSheets)
    {
        if (m_subtrees.Count == 0)
        {
            return;
        }

        int first = outSheets.Count;
        for (Node? n = widget; n != null; n = n.Parent)
        {
            foreach (SubtreeSheet s in m_subtrees)
            {
                if (ReferenceEquals(RootOf(s), n))
                {
                    outSheets.Add(s.Sheet);
                }
            }
        }

        // Innermost first so far, so reversed.
        int a = first;
        int b = outSheets.Count - 1;
        while (a < b)
        {
            (outSheets[a], outSheets[b]) = (outSheets[b], outSheets[a]);
            a++;
            b--;
        }
    }

    /// The rules matching `widget`, or its `part`, over every origin. See the file comment.
    private void Collect(UIWidget widget, List<StyleSheet> subtrees, ReadOnlySpan<char> part,
        uint partStates, AncestorFilter? ancestors, List<StyleRuleMatch> matches)
    {
        m_userAgent.CollectMatches(widget, m_context, true, part, 0, matches, partStates,
            ancestors);
        m_sheet.CollectMatches(widget, m_context, true, part, 1, matches, partStates, ancestors);

        uint origin = 2;
        foreach (StyleSheet sheet in subtrees)
        {
            sheet.CollectMatches(widget, m_context, true, part, origin++, matches, partStates,
                ancestors);
        }
    }

    /// The sheet at a match's origin.
    private StyleSheet SheetAt(uint origin, List<StyleSheet> subtrees) =>
        (origin == 0) ? m_userAgent : ((origin == 1) ? m_sheet : subtrees[(int)origin - 2]);

    /// The cascade for `widget`, or its `part`, over every origin, into `outStyle`.
    private void ResolveFor(UIWidget widget, List<StyleSheet> subtrees, ReadOnlySpan<char> part,
        ResolvedStyle? inherited, uint partStates, ResolvedStyle outStyle)
    {
        List<StyleRuleMatch> matches = [];

        // The filter only inside ApplyTree's walk, where the ancestors are this widget's.
        Collect(widget, subtrees, part, partStates, m_filtering ? m_ancestors : null, matches);

        ReadOnlySpan<InlineStyleDeclaration> inlineStyle = (part.Length == 0)
            ? widget.InlineStyleSpan
            : default;

        StyleSheet.Cascade(matches, inherited, inlineStyle, outStyle);
    }

    /// The sheet's @import, through the resource provider. See the file comment.
    private void ExpandImports()
    {
        m_importsExpanded = true;
        ExpandSheetImports();

        // Sprites: a url() naming one, in either sheet, as its image and region. After the
        // imports, which may be what declared the spritesheet.
        List<Spritesheet> sprites = [];
        foreach (Spritesheet s in m_userAgent.Spritesheets)
        {
            Spritesheet copy = new Spritesheet();
            copy.Set(s);
            sprites.Add(copy);
        }

        foreach (Spritesheet s in m_sheet.Spritesheets)
        {
            Spritesheet copy = new Spritesheet();
            copy.Set(s);
            sprites.Add(copy);
        }

        if (sprites.Count == 0)
        {
            return;
        }

        Spritesheet[] all = [.. sprites];
        m_userAgent.ResolveSprites(all);
        m_sheet.ResolveSprites(all);
        ClearCache();
        m_allDirty = true;
    }

    private void ExpandSheetImports()
    {
        if ((m_resources == null) || (m_sheet.Imports.Count == 0))
        {
            return;
        }

        List<string> chain = [m_sheet.Name];
        ExpandImportsOf(m_sheet, chain);
        ClearCache();
        m_allDirty = true;
        m_relationsKnown = false;
    }

    private void ExpandImportsOf(StyleSheet sheet, List<string> chain)
    {
        List<string> imports = [.. sheet.Imports];

        // The last first, so each goes in front of the rest.
        for (int i = imports.Count - 1; i >= 0; i--)
        {
            bool cycle = false;
            foreach (string seen in chain)
            {
                cycle = cycle || string.Equals(seen, imports[i], StringComparison.Ordinal);
            }

            StringBuilder text = new StringBuilder();
            if (cycle || !m_resources!.LoadText(imports[i], text))
            {
                continue;
            }

            StyleSheet imported = new StyleSheet();
            CSSParser.Parse(text.ToString(), imports[i], imported);

            chain.Add(imports[i]);
            ExpandImportsOf(imported, chain);
            chain.RemoveAt(chain.Count - 1);

            sheet.PrependImported(imported);
        }
    }

    /// The sheets' @font-face, through the host's loader: the user agent's, the GUI's and each
    /// page's. See the file comment on the name.
    private void LoadFontFaces()
    {
        m_fontFacesLoaded = true;
        if (m_fontFaceLoader == null)
        {
            return;
        }

        StringBuilder face = new StringBuilder();
        LoadFontFaces(m_userAgent, face);
        LoadFontFaces(m_sheet, face);
        foreach (SubtreeSheet subtree in m_subtrees)
        {
            LoadFontFaces(subtree.Sheet, face);
        }
    }

    private void LoadFontFaces(StyleSheet sheet, StringBuilder face)
    {
        foreach (FontFaceRule rule in sheet.FontFaces)
        {
            face.Clear();
            face.Append(rule.Family);
            face.Append(TextLayoutDetail.WeightSuffix(rule.Weight));
            if (rule.Italic)
            {
                face.Append(" Italic");
            }

            string name = face.ToString();
            if ((m_fontService != null) && m_fontService.HasFamily(name))
            {
                continue;
            }

            m_fontFaceLoader!(name, rule.Source);
        }
    }

    /// A @keyframes by name: the innermost subtree's, then the GUI's, then the user agent's.
    private Keyframes? FindKeyframes(List<StyleSheet> subtrees, ReadOnlySpan<char> name)
    {
        for (int i = subtrees.Count; i > 0; i--)
        {
            Keyframes? k = subtrees[i - 1].FindKeyframes(name);
            if (k != null)
            {
                return k;
            }
        }

        return m_sheet.FindKeyframes(name) ?? m_userAgent.FindKeyframes(name);
    }

    /// A value that reads the viewport's size: a number in vw or vh, as `50vw` or
    /// `calc(100vh - 2px)`.
    private static bool ReadsViewport(ReadOnlySpan<char> value)
    {
        for (int i = 1; (i + 1) < value.Length; i++)
        {
            if ((value[i] == 'v') && ((value[i + 1] == 'w') || (value[i + 1] == 'h'))
                && (((value[i - 1] >= '0') && (value[i - 1] <= '9')) || (value[i - 1] == '.')))
            {
                return true;
            }
        }

        return false;
    }

    /// The widgets whose INLINE style reads the viewport restyle after a resize, the sheets
    /// reading none of it.
    private static void MarkViewportReaders(Node node)
    {
        if (node is UINode ui)
        {
            foreach (InlineStyleDeclaration d in ui.InlineStyle)
            {
                if (ReadsViewport(d.Value))
                {
                    node.MarkStyleDirty(false);
                    break;
                }
            }
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                MarkViewportReaders(child);
            }
        }
    }

    /// What the sheets read through an ancestor and through a sibling, whether any reads siblings
    /// or the viewport, and the media queries a resize asks again. See the file comment.
    private void LearnRelations()
    {
        m_ancestorStates = 0;
        m_siblingStates = 0;
        m_readsSiblings = false;
        m_siblingReadsAbove.Clear();
        m_ancestorStateReads.Clear();
        m_unplacedAncestorStates = 0;
        m_sheetsReadViewport = false;
        m_sizeQueries.Clear();

        Learn(m_userAgent);
        Learn(m_sheet);
        foreach (SubtreeSheet s in m_subtrees)
        {
            Learn(s.Sheet);
        }

        m_relationsKnown = true;

        void Learn(StyleSheet sheet)
        {
            foreach (StyleRule rule in sheet.Rules)
            {
                if (rule.Media.FeatureCount != 0)
                {
                    // Any feature, the size's among them perhaps.
                    m_sizeQueries.Add(rule.Media);
                }

                foreach (StyleProperty p in rule.Properties)
                {
                    m_sheetsReadViewport = m_sheetsReadViewport || ReadsViewport(p.Value);
                }

                rule.Selector.CollectRelationStates(ref m_ancestorStates, ref m_siblingStates);
                m_readsSiblings = m_readsSiblings || rule.Selector.ReadsSiblings;

                rule.Selector.ForEachSiblingReadAbove(compound =>
                {
                    StyleSelectorRule copy = new StyleSelectorRule();
                    copy.Set(compound);
                    m_siblingReadsAbove.Add(copy);
                });

                rule.Selector.ForEachStateReadAbove(
                    (compound, states) =>
                    {
                        AncestorStateRead read = new AncestorStateRead { States = states };
                        read.Compound.Set(compound);
                        m_ancestorStateReads.Add(read);
                    },
                    ref m_unplacedAncestorStates);
            }
        }
    }
}
