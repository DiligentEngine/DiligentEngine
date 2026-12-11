using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// The sheet itself: an ordered list of rules, what it indexes them by, and the cascade.
//
// THE INDEX IS WHAT MAKES A LARGE SHEET CHEAP. A rule is filed under its subject compound's key,
// which is its id, else its FIRST class, else its tag; a subject with none of those is tried on
// every element. An element then tries only the lists its own id, classes and tag name name, so a
// sheet of a thousand rules costs what could match rather than a thousand selector walks. The
// keys are hashes, so a collision only adds candidates, which the full match turns away.
//
// THE FIRST CLASS, NOT ALL OF THEM. A rule `.a.b` is filed once, under `a`; an element carrying
// only `b` therefore never sees it, which is correct, because the rule needs both.
//
// THE INDEX IS BUILT LAZILY AND INVALIDATED BY ANYTHING THAT TOUCHES THE RULES, which is why
// AddRule, MutableRule, ResolveSprites and PrependImported all clear the flag rather than trying
// to patch it.
//
// A CASCADE RUNS LOW TO HIGH, so the later value simply overwrites. That is why ResolvedStyle's
// setter is the thing that enforces !important rather than this: the sort puts the winner last and
// the setter refuses to let a later NORMAL value overwrite an earlier important one.
//
// CUSTOM PROPERTIES GO FIRST, ALL OF THEM, before any declaration is read. A var() in any
// declaration may name a token declared by a rule of lower specificity or by an ancestor, so the
// whole set has to exist before the first substitution.
//
// currentColor IS SETTLED BETWEEN THOSE TWO PASSES. It needs the winning `color` of this cascade,
// and every other declaration may read it, so it cannot wait for the declaration pass and cannot
// be computed before the custom properties it may itself be built from.
//
// A SORT THAT MUST BE STABLE, done as an insertion sort over a list that is almost always short.
// Two rules of the same origin and specificity are ordered by their place in the sheet, and a
// sort that reordered equal elements would make a sheet's last word stop winning.
//
// PrependImported MOVES, IT DOES NOT COPY: an @import comes first in source order, so the
// imported rules go before this sheet's own and the imported sheet is emptied. Taking a copy
// would double every rule in memory for no gain, since the importing sheet now owns them.

public partial class StyleSheet
{
    private readonly List<StyleRule> m_rules = [];
    private readonly List<Keyframes> m_keyframes = [];
    private readonly List<FontFaceRule> m_fontFaces = [];
    private readonly List<string> m_imports = [];
    private readonly List<Spritesheet> m_spritesheets = [];
    private readonly RuleIndex m_index = new RuleIndex();

    private string m_name = string.Empty;

    /// Its name, for a diagnostic to say which sheet a rule came from.
    public string Name
    {
        get => m_name;
        set => m_name = value;
    }

    public int RuleCount => m_rules.Count;

    public IReadOnlyList<StyleRule> Rules => m_rules;

    public IReadOnlyList<FontFaceRule> FontFaces => m_fontFaces;

    public int KeyframesCount => m_keyframes.Count;

    public IReadOnlyList<Keyframes> AllKeyframes => m_keyframes;

    public IReadOnlyList<string> Imports => m_imports;

    public IReadOnlyList<Spritesheet> Spritesheets => m_spritesheets;

    /// The cascade of `matches`, from any sheets, into `outStyle`. See the file comment on the
    /// order of the passes.
    public static void Cascade(List<StyleRuleMatch> matches, ResolvedStyle? inherited,
        ReadOnlySpan<InlineStyleDeclaration> inlineStyle, ResolvedStyle outStyle)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(outStyle);

        SortMatches(matches);
        outStyle.Clear();

        // Custom properties first, all of them. See the file comment.
        foreach (StyleRuleMatch m in matches)
        {
            foreach (StyleProperty p in m.Rule!.Properties)
            {
                if (ResolvedStyle.IsCustomProperty(p.Name))
                {
                    outStyle.SetParsed(p.Name, p.Value, null, p.Important);
                }
            }
        }

        foreach (InlineStyleDeclaration d in inlineStyle)
        {
            if (ResolvedStyle.IsCustomProperty(d.Name))
            {
                outStyle.SetParsed(d.Name, d.Value, null, false);
            }
        }

        if (inherited != null)
        {
            outStyle.InheritCustomProperties(inherited);
        }

        // currentColor's colour, before anything reads it. See the file comment.
        {
            StyleProperty? winner = null;
            string inlineColor = string.Empty;
            foreach (StyleRuleMatch m in matches)
            {
                foreach (StyleProperty p in m.Rule!.Properties)
                {
                    if (string.Equals(p.Name, "color", StringComparison.Ordinal)
                        && ((winner == null) || p.Important || !winner.Important))
                    {
                        winner = p;
                    }
                }
            }

            foreach (InlineStyleDeclaration d in inlineStyle)
            {
                if (string.Equals(d.Name, "color", StringComparison.Ordinal)
                    && ((winner == null) || !winner.Important))
                {
                    inlineColor = d.Value;
                }
            }

            if (inlineColor.Length != 0)
            {
                outStyle.SetCurrentColor(inlineColor, inherited);
            }
            else if (winner != null)
            {
                outStyle.SetCurrentColor(winner.Value, inherited);
            }
        }

        StringBuilder text = new StringBuilder();
        foreach (StyleRuleMatch m in matches)
        {
            foreach (StyleProperty p in m.Rule!.Properties)
            {
                if (ResolvedStyle.IsCustomProperty(p.Name))
                {
                    continue;
                }

                if (!p.Cached)
                {
                    Cache(p);
                }

                if (p.CacheValid)
                {
                    foreach (StyleLonghandValue longhand in p.Longhands)
                    {
                        outStyle.SetParsed(longhand.Name, longhand.Text, longhand.Value,
                            p.Important);
                    }

                    continue;
                }

                if (outStyle.ResolveText(p.Name, p.Value, inherited, text))
                {
                    outStyle.SetDeclaration(p.Name, text.ToString(), p.Important);
                }
            }
        }

        foreach (InlineStyleDeclaration d in inlineStyle)
        {
            if (ResolvedStyle.IsCustomProperty(d.Name))
            {
                continue;
            }

            if (outStyle.ResolveText(d.Name, d.Value, inherited, text))
            {
                outStyle.SetDeclaration(d.Name, text.ToString(), false);
            }
        }
    }

    /// Where each longhand came from, as Cascade applies them. For the inspector, not the frame.
    public static void Trace(List<StyleRuleMatch> matches,
        ReadOnlySpan<InlineStyleDeclaration> inlineStyle, List<LonghandTrace> outTraces)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(outTraces);

        SortMatches(matches);

        // In the order the cascade applies them: the longhand's place in `outTraces`, and the
        // declaration, which goes to that longhand's list.
        List<(int Longhand, DeclarationTrace Declaration)> applied = [];

        foreach (StyleRuleMatch m in matches)
        {
            foreach (StyleProperty p in m.Rule!.Properties)
            {
                Declare(p.Name, p.Value, m.Rule, m.Origin, p.Important);
            }
        }

        foreach (InlineStyleDeclaration d in inlineStyle)
        {
            Declare(d.Name, d.Value, null, 0, false);
        }

        // Precedence: an important one over every normal one, then the later over the earlier.
        for (int i = applied.Count - 1; i >= 0; i--)
        {
            if (applied[i].Declaration.Important)
            {
                outTraces[applied[i].Longhand].Declarations.Add(applied[i].Declaration);
            }
        }

        for (int i = applied.Count - 1; i >= 0; i--)
        {
            if (!applied[i].Declaration.Important)
            {
                outTraces[applied[i].Longhand].Declarations.Add(applied[i].Declaration);
            }
        }

        void Add(ReadOnlySpan<char> name, DeclarationTrace d)
        {
            int at = outTraces.Count;
            for (int i = 0; i < outTraces.Count; i++)
            {
                if (name.Equals(outTraces[i].Name, StringComparison.Ordinal))
                {
                    at = i;
                }
            }

            if (at == outTraces.Count)
            {
                outTraces.Add(new LonghandTrace { Name = name.ToString() });
            }

            applied.Add((at, d));
        }

        void Declare(ReadOnlySpan<char> name, ReadOnlySpan<char> value, StyleRule? rule,
            uint origin, bool important)
        {
            if (ResolvedStyle.IsCustomProperty(name))
            {
                Add(name, new DeclarationTrace(rule, origin, value, important));
                return;
            }

            List<StyleLonghand> longhands = [];
            if (StyleProperties.ExpandStyleShorthand(name, value, longhands))
            {
                foreach (StyleLonghand l in longhands)
                {
                    Add(l.Name, new DeclarationTrace(rule, origin, l.Text, important));
                }
            }
        }
    }

    public void AddRule(StyleRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        m_rules.Add(rule);
        m_index.Built = false;
    }

    /// The sheet's own copy of `rule`, to be changed in place; the index is invalidated because
    /// the change may be to its selector.
    public StyleRule? MutableRule(StyleRule rule)
    {
        foreach (StyleRule r in m_rules)
        {
            if (ReferenceEquals(r, rule))
            {
                m_index.Built = false;
                return r;
            }
        }

        return null;
    }

    public void AddKeyframes(Keyframes keyframes) => m_keyframes.Add(keyframes);

    public void AddFontFace(FontFaceRule face) => m_fontFaces.Add(face);

    public void AddImport(ReadOnlySpan<char> path) => m_imports.Add(path.ToString());

    public void AddSpritesheet(Spritesheet sheet) => m_spritesheets.Add(sheet);

    /// Makes this a copy of `other`: its rules, keyframes, font faces, imports and spritesheets.
    public void Set(StyleSheet other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_rules.Clear();
        foreach (StyleRule r in other.m_rules)
        {
            StyleRule copy = new StyleRule();
            copy.Set(r);
            m_rules.Add(copy);
        }

        m_keyframes.Clear();
        foreach (Keyframes k in other.m_keyframes)
        {
            Keyframes copy = new Keyframes();
            copy.Set(k);
            m_keyframes.Add(copy);
        }

        m_fontFaces.Clear();
        foreach (FontFaceRule f in other.m_fontFaces)
        {
            FontFaceRule copy = new FontFaceRule();
            copy.Set(f);
            m_fontFaces.Add(copy);
        }

        m_imports.Clear();
        m_imports.AddRange(other.m_imports);

        m_spritesheets.Clear();
        foreach (Spritesheet s in other.m_spritesheets)
        {
            Spritesheet copy = new Spritesheet();
            copy.Set(s);
            m_spritesheets.Add(copy);
        }

        m_name = other.m_name;
        m_index.Built = false;
    }

    /// Rewrites each `url(sprite-name)` in this sheet as the sprite's image and region.
    public void ResolveSprites(ReadOnlySpan<Spritesheet> sheets)
    {
        StringBuilder output = new StringBuilder();
        foreach (StyleRule rule in m_rules)
        {
            foreach (StyleProperty p in rule.Properties)
            {
                string value = p.Value;
                if (!value.Contains("url(", StringComparison.Ordinal))
                {
                    continue;
                }

                output.Clear();
                bool changed = false;
                int i = 0;
                while (i < value.Length)
                {
                    if (((i + 4) > value.Length)
                        || !value.AsSpan(i, 4).Equals("url(", StringComparison.Ordinal))
                    {
                        output.Append(value[i++]);
                        continue;
                    }

                    int close = i + 4;
                    while ((close < value.Length) && (value[close] != ')'))
                    {
                        close++;
                    }

                    ReadOnlySpan<char> name =
                        ParseUtil.Trim(value.AsSpan((i + 4)..close));
                    if ((name.Length >= 2) && ((name[0] == '"') || (name[0] == '\''))
                        && (name[^1] == name[0]))
                    {
                        name = name[1..^1];
                    }

                    Sprite? found = null;
                    Spritesheet? inSheet = null;
                    foreach (Spritesheet sheet in sheets)
                    {
                        foreach (Sprite sprite in sheet.Sprites)
                        {
                            if ((found == null)
                                && name.Equals(sprite.Name, StringComparison.Ordinal))
                            {
                                found = sprite;
                                inSheet = sheet;
                            }
                        }
                    }

                    if (found == null)
                    {
                        output.Append(value.AsSpan(i, close - i));
                        i = close;
                        continue;
                    }

                    output.Append("url(");
                    output.Append(inSheet!.Source);
                    output.Append(CultureInfo.InvariantCulture,
                        $"#xywh={found.X},{found.Y},{found.Width},{found.Height}");
                    i = close;
                    changed = true;
                }

                if (changed)
                {
                    rule.SetProperty(p.Name, output.ToString(), p.Important);
                }
            }
        }

        m_index.Built = false;
    }

    /// Puts `imported`'s rules before its own and empties it. See the file comment.
    public void PrependImported(StyleSheet imported)
    {
        ArgumentNullException.ThrowIfNull(imported);

        List<StyleRule> own = [.. m_rules];
        m_rules.Clear();
        m_rules.AddRange(imported.m_rules);
        m_rules.AddRange(own);
        imported.m_rules.Clear();
        imported.m_index.Built = false;

        m_keyframes.AddRange(imported.m_keyframes);
        imported.m_keyframes.Clear();
        m_fontFaces.AddRange(imported.m_fontFaces);
        imported.m_fontFaces.Clear();
        m_spritesheets.AddRange(imported.m_spritesheets);
        imported.m_spritesheets.Clear();

        m_index.Built = false;
    }

    /// The keyframes named `name`, or null.
    public Keyframes? FindKeyframes(ReadOnlySpan<char> name)
    {
        foreach (Keyframes k in m_keyframes)
        {
            if (name.Equals(k.Name, StringComparison.Ordinal))
            {
                return k;
            }
        }

        return null;
    }

    /// The rules of this sheet that match `element` under `context`. See the file comment on the
    /// index.
    public void CollectMatches(UIWidget element, MediaContext context, bool applyPseudo,
        ReadOnlySpan<char> pseudoElement, uint origin, List<StyleRuleMatch> outMatches,
        uint partStates = 0, AncestorFilter? ancestors = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(outMatches);

        RuleIndex index = Index();

        string part = pseudoElement.ToString();

        TryKey(index.ById, element.Id);
        foreach (string cls in element.Classes)
        {
            TryKey(index.ByClass, cls);
        }

        TryKey(index.ByTag, element.Tag);
        TryRules(index.Universal);

        void TryRules(List<uint> candidates)
        {
            foreach (uint i in candidates)
            {
                StyleRule rule = m_rules[(int)i];
                // The part name as a string: a local function may not capture a span.
                if (!string.Equals(part, rule.Selector.PseudoElement,
                    StringComparison.Ordinal))
                {
                    continue;
                }

                if (applyPseudo && ((rule.Selector.PartPseudoClasses & ~partStates) != 0))
                {
                    continue;
                }

                if ((ancestors != null) && !ancestors.MayMatch(rule.Selector))
                {
                    continue;
                }

                bool mediaActive = rule.Media.IsEmpty || rule.Media.Evaluate(context);
                if (mediaActive && rule.Selector.Select(element, applyPseudo))
                {
                    outMatches.Add(new StyleRuleMatch(rule, origin, rule.Specificity, i));
                }
            }
        }

        void TryKey(Dictionary<ulong, List<uint>> map, ReadOnlySpan<char> key)
        {
            if ((key.Length != 0)
                && map.TryGetValue(Hashing.HashText(key), out List<uint>? candidates))
            {
                TryRules(candidates);
            }
        }
    }

    /// The cascade for `element` against this sheet alone, under the default media context.
    public void Resolve(UIWidget element, ResolvedStyle outStyle) =>
        Resolve(element, new MediaContext(), true, default, null, outStyle);

    public void Resolve(UIWidget element, MediaContext context, ResolvedStyle outStyle) =>
        Resolve(element, context, true, default, null, outStyle);

    /// With `pseudoElement` empty this is the element's own style; pass a part name to resolve
    /// the cascade for that widget part.
    public void Resolve(UIWidget element, MediaContext context, bool applyPseudo,
        ReadOnlySpan<char> pseudoElement, ResolvedStyle? inherited, ResolvedStyle outStyle)
    {
        List<StyleRuleMatch> matches = [];
        CollectMatches(element, context, applyPseudo, pseudoElement, 0, matches);
        Cascade(matches, inherited, default, outStyle);
    }

    /// A stable insertion sort. See the file comment.
    private static void SortMatches(List<StyleRuleMatch> matches)
    {
        for (int a = 1; a < matches.Count; a++)
        {
            StyleRuleMatch key = matches[a];
            int b = a;
            while ((b > 0) && Before(key, matches[b - 1]))
            {
                matches[b] = matches[b - 1];
                b--;
            }

            matches[b] = key;
        }
    }

    private static bool Before(StyleRuleMatch a, StyleRuleMatch b)
    {
        if (a.Origin != b.Origin)
        {
            return a.Origin < b.Origin;
        }

        if (a.Specificity != b.Specificity)
        {
            return a.Specificity < b.Specificity;
        }

        return a.Order < b.Order;
    }

    /// A declaration without var() expands and parses once, its longhands cached on it.
    private static void Cache(StyleProperty p)
    {
        p.Cached = true;

        if (p.Value.Contains("var(", StringComparison.Ordinal))
        {
            // Re-substituted each cascade.
            return;
        }

        if (ResolvedStyle.HasCurrentColor(p.Value))
        {
            // Its colour is each element's.
            return;
        }

        List<StyleLonghand> longhands = [];
        if (!StyleProperties.ExpandStyleShorthand(p.Name, p.Value, longhands))
        {
            // A shorthand that does not parse sets nothing, every time.
            p.CacheValid = true;
            return;
        }

        foreach (StyleLonghand longhand in longhands)
        {
            StyleLonghandValue value = new StyleLonghandValue
            {
                Name = longhand.Name,
                Text = longhand.Text,
            };
            ResolvedStyle.ParseLonghand(longhand.Name, longhand.Text, value.Value);
            p.Longhands.Add(value);
        }

        p.CacheValid = true;
    }

    private static void AddToIndex(Dictionary<ulong, List<uint>> map, ReadOnlySpan<char> key,
        uint at)
    {
        ulong hash = Hashing.HashText(key);
        if (map.TryGetValue(hash, out List<uint>? list))
        {
            list.Add(at);
        }
        else
        {
            map[hash] = [at];
        }
    }

    /// The index, built on first use. See the file comment on the first class.
    private RuleIndex Index()
    {
        if (m_index.Built)
        {
            return m_index;
        }

        m_index.Clear();
        for (int i = 0; i < m_rules.Count; i++)
        {
            StyleSelector selector = m_rules[i].Selector;
            if (selector.IsEmpty)
            {
                continue;
            }

            StyleSelectorRule subject = selector.RuleAt(selector.RuleCount - 1);
            if (subject.IsNever)
            {
                // Matches nothing.
                continue;
            }

            uint at = (uint)i;
            if (subject.Id.Length != 0)
            {
                AddToIndex(m_index.ById, subject.Id, at);
            }
            else if (subject.Classes.Count != 0)
            {
                AddToIndex(m_index.ByClass, subject.Classes[0], at);
            }
            else if (subject.Tag.Length != 0)
            {
                AddToIndex(m_index.ByTag, subject.Tag, at);
            }
            else
            {
                m_index.Universal.Add(at);
            }
        }

        m_index.Built = true;
        return m_index;
    }

    // The rules by their subject compound's key. See the file comment.
    private partial class RuleIndex
    {
        public Dictionary<ulong, List<uint>> ById { get; } = [];

        public Dictionary<ulong, List<uint>> ByClass { get; } = [];

        public Dictionary<ulong, List<uint>> ByTag { get; } = [];

        public List<uint> Universal { get; } = [];

        public bool Built { get; set; }

        public void Clear()
        {
            ById.Clear();
            ByClass.Clear();
            ByTag.Clear();
            Universal.Clear();
            Built = false;
        }
    }
}
