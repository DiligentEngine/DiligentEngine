using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// MediaQuery and MediaContext: `@media` condition evaluation. A comma list of queries, any one
// matching, each optionally `not`, a media type (`all`, `screen`; `print` never) and feature tests
// joined by `and`: width, height and resolution (min-, max-, exact), orientation, and the host's
// preferences, prefers-color-scheme, prefers-contrast and prefers-reduced-motion, and `input`,
// the kind in use. A rule carries an optional MediaQuery; the sheet's resolution skips rules whose
// query does not match the MediaContext, and a query naming any other feature matches nothing.
// Deferred: aspect-ratio, range syntax and `or` inside a query.
//
// MEDIACONTEXT MUST BE MADE, NOT DEFAULTED. Its Dpi is 96 and its DarkScheme is true, so
// `default(MediaContext)` would describe a 0 dpi light viewport that no host ever has. The Beef
// wrote `this()` here for that reason, C# needs the explicit constructor for the same one, and the
// model layer is where forgetting it cost ten failing tests.

/// How much contrast the user asks for (CSS's prefers-contrast).
public enum ContrastPreference : byte
{
    NoPreference,
    More,
    Less,
}

/// The environment a media query is evaluated against: the viewport, and what the host knows of
/// the user's preferences (its platform's dark mode, contrast and reduced-motion settings).
public partial struct MediaContext : IEquatable<MediaContext>
{
    public float Width = 0.0f;

    public float Height = 0.0f;

    public float Dpi = 96.0f;

    /// prefers-color-scheme: dark, else light.
    public bool DarkScheme = true;

    public ContrastPreference Contrast = ContrastPreference.NoPreference;

    /// prefers-reduced-motion: reduce.
    public bool ReducedMotion = false;

    /// `input`: what drives the GUI now.
    public InputKind Input = InputKind.Pointer;

    public MediaContext()
    {
    }

    public MediaContext(float width, float height, float dpi)
    {
        Width = width;
        Height = height;
        Dpi = dpi;
    }

    public static bool operator ==(MediaContext a, MediaContext b) =>
        (a.Width == b.Width) && (a.Height == b.Height) && (a.Dpi == b.Dpi)
        && (a.DarkScheme == b.DarkScheme) && (a.Contrast == b.Contrast)
        && (a.ReducedMotion == b.ReducedMotion) && (a.Input == b.Input);

    public static bool operator !=(MediaContext a, MediaContext b) => !(a == b);

    public readonly bool Equals(MediaContext other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is MediaContext other) && (this == other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(Width, Height, Dpi, DarkScheme, Contrast, ReducedMotion, Input);
}

public enum MediaFeatureType
{
    MinWidth,
    MaxWidth,
    MinHeight,
    MaxHeight,
    Width,
    Height,

    /// In dpi: 1dppx (1x) is 96dpi.
    MinResolution,
    MaxResolution,
    Resolution,

    /// orientation: portrait (height at least width).
    Portrait,
    Landscape,

    /// prefers-color-scheme.
    Dark,
    Light,

    /// prefers-contrast.
    ContrastMore,
    ContrastLess,

    /// prefers-contrast: no-preference.
    ContrastNone,

    /// (prefers-contrast): any preference.
    ContrastAny,

    /// prefers-reduced-motion: reduce.
    ReduceMotion,
    NoMotionPreference,

    /// input: pointer (the input kind in use, not a device's presence).
    InputPointer,
    InputKeyboard,
    InputPad,
}

public partial struct MediaFeature
{
    public MediaFeature(MediaFeatureType type, float value)
    {
        Type = type;
        Value = value;
    }

    public MediaFeatureType Type { get; set; }

    public float Value { get; set; }
}

/// A list of queries, any one of which matching matches; each a conjunction of feature tests,
/// perhaps negated. An empty list always matches; a query with a feature the GUI does not know
/// never does (CSS's "not all"), so a rule written for a feature it cannot test is not applied
/// everywhere.
public partial class MediaQuery
{
    private readonly List<Query> m_queries = [];

    public MediaQuery()
    {
    }

    public MediaQuery(ReadOnlySpan<char> text) => Parse(text);

    public bool IsEmpty => m_queries.Count == 0;

    /// The feature tests of every query in the list.
    public int FeatureCount
    {
        get
        {
            int n = 0;
            foreach (Query q in m_queries)
            {
                n += q.Features.Count;
            }

            return n;
        }
    }

    public void Set(MediaQuery other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_queries.Clear();
        foreach (Query q in other.m_queries)
        {
            Query copy = new Query
            {
                Not = q.Not,
                Never = q.Never,
            };
            copy.Features.AddRange(q.Features);
            m_queries.Add(copy);
        }
    }

    public bool Evaluate(MediaContext context)
    {
        if (m_queries.Count == 0)
        {
            return true;
        }

        foreach (Query q in m_queries)
        {
            if (EvaluateQuery(q, context))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateQuery(Query q, MediaContext c)
    {
        if (q.Never)
        {
            return false;
        }

        bool all = true;
        foreach (MediaFeature f in q.Features)
        {
            all = all && EvaluateFeature(f, c);
        }

        return all != q.Not;
    }

    private static bool EvaluateFeature(MediaFeature f, MediaContext c) => f.Type switch
    {
        MediaFeatureType.MinWidth => c.Width >= f.Value,
        MediaFeatureType.MaxWidth => c.Width <= f.Value,
        MediaFeatureType.MinHeight => c.Height >= f.Value,
        MediaFeatureType.MaxHeight => c.Height <= f.Value,
        MediaFeatureType.Width => c.Width == f.Value,
        MediaFeatureType.Height => c.Height == f.Value,
        MediaFeatureType.MinResolution => c.Dpi >= f.Value,
        MediaFeatureType.MaxResolution => c.Dpi <= f.Value,
        MediaFeatureType.Resolution => c.Dpi == f.Value,
        MediaFeatureType.Portrait => c.Height >= c.Width,
        MediaFeatureType.Landscape => c.Width > c.Height,
        MediaFeatureType.Dark => c.DarkScheme,
        MediaFeatureType.Light => !c.DarkScheme,
        MediaFeatureType.ContrastMore => c.Contrast == ContrastPreference.More,
        MediaFeatureType.ContrastLess => c.Contrast == ContrastPreference.Less,
        MediaFeatureType.ContrastNone => c.Contrast == ContrastPreference.NoPreference,
        MediaFeatureType.ContrastAny => c.Contrast != ContrastPreference.NoPreference,
        MediaFeatureType.ReduceMotion => c.ReducedMotion,
        MediaFeatureType.NoMotionPreference => !c.ReducedMotion,
        MediaFeatureType.InputPointer => c.Input == InputKind.Pointer,
        MediaFeatureType.InputKeyboard => c.Input == InputKind.Keyboard,
        MediaFeatureType.InputPad => c.Input == InputKind.Pad,

        // The Beef's switch was exhaustive over the enum and carried no default; C# requires an
        // arm, and a feature outside the list above cannot be tested.
        _ => false,
    };

    /// One "(feature: value)" or "(feature)" group; false for one it cannot test.
    private static bool ParseFeature(ReadOnlySpan<char> group, List<MediaFeature> outFeatures)
    {
        int colon = group.Length;
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] == ':')
            {
                colon = i;
                break;
            }
        }

        ReadOnlySpan<char> name = ParseUtil.Trim(group[..colon]);
        ReadOnlySpan<char> text = (colon < group.Length)
            ? ParseUtil.Trim(group[(colon + 1)..])
            : default;

        bool Keyword(MediaFeatureType type)
        {
            outFeatures.Add(new MediaFeature(type, 0.0f));
            return true;
        }

        if (name.Equals("orientation", StringComparison.Ordinal))
        {
            if (text.Equals("portrait", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.Portrait);
            }

            if (text.Equals("landscape", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.Landscape);
            }

            return false;
        }

        if (name.Equals("prefers-color-scheme", StringComparison.Ordinal))
        {
            if (text.Equals("dark", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.Dark);
            }

            if (text.Equals("light", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.Light);
            }

            return false;
        }

        if (name.Equals("prefers-contrast", StringComparison.Ordinal))
        {
            if (text.Length == 0)
            {
                return Keyword(MediaFeatureType.ContrastAny);
            }

            if (text.Equals("more", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.ContrastMore);
            }

            if (text.Equals("less", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.ContrastLess);
            }

            if (text.Equals("no-preference", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.ContrastNone);
            }

            return false;
        }

        if (name.Equals("input", StringComparison.Ordinal))
        {
            if (text.Equals("pointer", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.InputPointer);
            }

            if (text.Equals("keyboard", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.InputKeyboard);
            }

            if (text.Equals("pad", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.InputPad);
            }

            return false;
        }

        if (name.Equals("prefers-reduced-motion", StringComparison.Ordinal))
        {
            if ((text.Length == 0) || text.Equals("reduce", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.ReduceMotion);
            }

            if (text.Equals("no-preference", StringComparison.Ordinal))
            {
                return Keyword(MediaFeatureType.NoMotionPreference);
            }

            return false;
        }

        if (colon >= group.Length)
        {
            // Another boolean feature: none is known.
            return false;
        }

        bool resolution = name.Equals("min-resolution", StringComparison.Ordinal)
            || name.Equals("max-resolution", StringComparison.Ordinal)
            || name.Equals("resolution", StringComparison.Ordinal);
        float? value = resolution ? ParseResolution(text) : CSSValues.ParseLength(text);
        if (!value.HasValue)
        {
            return false;
        }

        MediaFeatureType type;
        if (name.Equals("min-width", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MinWidth;
        }
        else if (name.Equals("max-width", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MaxWidth;
        }
        else if (name.Equals("min-height", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MinHeight;
        }
        else if (name.Equals("max-height", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MaxHeight;
        }
        else if (name.Equals("width", StringComparison.Ordinal))
        {
            type = MediaFeatureType.Width;
        }
        else if (name.Equals("height", StringComparison.Ordinal))
        {
            type = MediaFeatureType.Height;
        }
        else if (name.Equals("min-resolution", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MinResolution;
        }
        else if (name.Equals("max-resolution", StringComparison.Ordinal))
        {
            type = MediaFeatureType.MaxResolution;
        }
        else if (name.Equals("resolution", StringComparison.Ordinal))
        {
            type = MediaFeatureType.Resolution;
        }
        else
        {
            // A feature it does not know.
            return false;
        }

        outFeatures.Add(new MediaFeature(type, value.Value));
        return true;
    }

    /// `2dppx`, `2x` or `192dpi`, in dpi.
    private static float? ParseResolution(ReadOnlySpan<char> text)
    {
        // The Beef's two local functions closed over `text`. A C# local function may not CAPTURE a
        // parameter of ref-like type, so each takes the span instead; `static` on both says there
        // is nothing captured at all.
        static float? Number(ReadOnlySpan<char> t, int suffix) =>
            CSSValues.ParseLength(t[..^suffix]);

        static bool EndsWith(ReadOnlySpan<char> t, string unit) => (t.Length > unit.Length)
            && t[^unit.Length..].Equals(unit, StringComparison.Ordinal);

        if (EndsWith(text, "dppx"))
        {
            float? n = Number(text, 4);
            if (n.HasValue)
            {
                return n.Value * 96.0f;
            }
        }

        if (EndsWith(text, "dpi"))
        {
            return Number(text, 3);
        }

        if (EndsWith(text, "x"))
        {
            float? n = Number(text, 1);
            if (n.HasValue)
            {
                return n.Value * 96.0f;
            }
        }

        return null;
    }

    private static Query ParseQuery(ReadOnlySpan<char> text)
    {
        Query q = new Query();
        int i = 0;
        int n = text.Length;

        // Words before and between the groups: `not`, `only`, a media type, `and`.
        void Word(ReadOnlySpan<char> w)
        {
            if (w.Equals("not", StringComparison.Ordinal))
            {
                q.Not = true;
            }
            else if (w.Equals("print", StringComparison.Ordinal))
            {
                q.Never = true;
            }
            else if (!w.Equals("and", StringComparison.Ordinal)
                && !w.Equals("only", StringComparison.Ordinal)
                && !w.Equals("all", StringComparison.Ordinal)
                && !w.Equals("screen", StringComparison.Ordinal))
            {
                // A type or a keyword it does not know.
                q.Never = true;
            }
        }

        while (i < n)
        {
            while ((i < n) && (text[i] == ' '))
            {
                i++;
            }

            if (i >= n)
            {
                break;
            }

            if (text[i] != '(')
            {
                int wordStart = i;
                while ((i < n) && (text[i] != ' ') && (text[i] != '('))
                {
                    i++;
                }

                Word(text[wordStart..i]);
                continue;
            }

            i++;
            int groupStart = i;
            while ((i < n) && (text[i] != ')'))
            {
                i++;
            }

            if (!ParseFeature(text[groupStart..i], q.Features))
            {
                q.Never = true;
            }

            if (i < n)
            {
                // Skip the closing parenthesis.
                i++;
            }
        }

        return q;
    }

    private void Parse(ReadOnlySpan<char> text)
    {
        // A comma list: each part a query, commas inside parentheses being the feature's own.
        int start = 0;
        int depth = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if ((i < text.Length) && (text[i] == '('))
            {
                depth++;
            }
            else if ((i < text.Length) && (text[i] == ')') && (depth > 0))
            {
                depth--;
            }
            else if ((i == text.Length) || ((text[i] == ',') && (depth == 0)))
            {
                ReadOnlySpan<char> part = ParseUtil.Trim(text[start..i]);
                if (part.Length != 0)
                {
                    m_queries.Add(ParseQuery(part));
                }

                start = i + 1;
            }
        }
    }

    private partial class Query
    {
        public List<MediaFeature> Features { get; } = [];

        public bool Not { get; set; }

        /// A feature it cannot test, or a type it is not (print): false, and `not` does not save
        /// it.
        public bool Never { get; set; }
    }
}
