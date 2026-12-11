using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.GUI.Inspector;
using Diligent.Imaging;

namespace Diligent.GUI.Testing;

// Helpers for tests of GUIs built with the GUI.
//
// A Finder names nodes: by CSS selector (the GUI's own engine) or by their text (a widget's
// reflected `Text`, the outermost of a widget and its parts), within another finder's match, shown
// ones only unless asked. A Tester drives one root on a fixed clock: every action is followed by a
// frame (update, style, layout), so a test reads what a user would see. Its actions are the user's:
// click, right click, double click, hover, drag, type, a key chord, a held direction, a pad button,
// files dropped. Each aims at the middle of what it found, and fails when something else lies
// there. A finder that expects one node and finds none or several fails, listing what it found and
// the tree around where it looked; failures go to a handler (a test's assertion) and are kept.
// CompareImages is the image tests' match: every channel within a tolerance on all but a small
// share of the pixels, with a picture of where they differ.
//
// WHERE THE BEEF WROTE FREE FUNCTIONS in `static {}` blocks, these are static classes, as every
// other Beef free function in this port became one; and a Finder holds STRINGS where the Beef held
// views, so the Beef's warning that the text it was made from must outlive it goes with them.

public static class Aiming
{
    /// The text a node shows: its reflected `Text` (a label's, a button's, a field's), or empty.
    public static string TextOf(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        for (GuiTypeInfo? t = node.GuiType; t != null; t = t.Base)
        {
            foreach (GuiPropertyInfo property in t.OwnProperties)
            {
                if (property.Name != "Text")
                {
                    continue;
                }

                return (GuiValue.TryCoerce(property.Get(node), typeof(string), out object? text)
                    && (text is string shown)) ? shown : string.Empty;
            }
        }

        return string.Empty;
    }

    /// The middle of `node` in `root`'s world (device pixels: where the dispatcher takes a
    /// pointer), and whether a pointer there reaches it: the node, or a part of it (a button's
    /// label), lies there; else `over` is what does (null: nothing). What a user's click on it
    /// would hit, so the editor's input tools and the tests cannot disagree.
    public static bool AimAt(SceneRoot root, Node node, out Float2 at, out Node? over)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(node);

        Rect box = node.ScreenBounds;
        at = new Float2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));

        // As input finds it: an open popup's first (a menu item, a dialog over a panel), then the
        // root's.
        EventDispatcher dispatcher = root.EventDispatcher;
        Node? hit = dispatcher.NodeAt(at);
        over = hit;
        for (Node? n = hit; n != null; n = n.Parent)
        {
            if (ReferenceEquals(n, node))
            {
                return true;
            }
        }

        // A part of it counts; what lies over it does not.
        for (Node? n = node; (hit != null) && (n != null); n = n.Parent)
        {
            if (ReferenceEquals(n, hit) && !ReferenceEquals(hit, root))
            {
                return true;
            }
        }

        return false;
    }
}

/// Which nodes a test means: by selector or text, within another finder's match, shown only unless
/// IncludingHidden. A finder is its steps, outermost first: each looks under the first node the
/// step before it found.
public readonly struct Finder : IEquatable<Finder>
{
    /// The most steps a finder holds (a finder within a finder within ...); Within past it throws.
    public const int MaxSteps = 8;

    private readonly Step[]? m_steps;
    private readonly int m_count;

    private Finder(Kind kind, string pattern)
    {
        m_steps = new Step[MaxSteps];
        m_steps[0] = new Step(kind, pattern);
        m_count = 1;
    }

    private Finder(Step[] steps, int count)
    {
        m_steps = steps;
        m_count = count;
    }

    private enum Kind : byte
    {
        Selector,
        Text,
        TextContaining,
    }

    /// The widgets a CSS selector matches ("#ok", "button.primary", "panel > label").
    public static Finder Selector(string selector) => new Finder(Kind.Selector, selector);

    /// The nodes showing exactly `text` (the outermost of a widget and the parts that show it).
    public static Finder Text(string text) => new Finder(Kind.Text, text);

    /// The nodes whose text holds `text`.
    public static Finder TextContaining(string text) => new Finder(Kind.TextContaining, text);

    /// "text=Show" or "text~=Sho" is by text, anything else a selector.
    public static Finder Parse(string spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        const string exact = "text=";
        const string containing = "text~=";
        if (spec.StartsWith(containing, StringComparison.Ordinal))
        {
            return TextContaining(spec[containing.Length..]);
        }

        if (spec.StartsWith(exact, StringComparison.Ordinal))
        {
            return Text(spec[exact.Length..]);
        }

        return Selector(spec);
    }

    public static bool operator ==(Finder left, Finder right) => left.Equals(right);

    public static bool operator !=(Finder left, Finder right) => !left.Equals(right);

    /// Only under what `scope` finds (the first of it, when it finds several).
    public Finder Within(Finder scope)
    {
        if (scope.m_count + m_count > MaxSteps)
        {
            throw new InvalidOperationException("a finder holds at most MaxSteps steps");
        }

        Step[] steps = new Step[MaxSteps];
        for (int i = 0; i < scope.m_count; i++)
        {
            steps[i] = scope.m_steps![i];
        }

        for (int i = 0; i < m_count; i++)
        {
            steps[scope.m_count + i] = m_steps![i];
        }

        return new Finder(steps, scope.m_count + m_count);
    }

    /// Hidden nodes too (not shown, or under a node not shown or out of the layout).
    public Finder IncludingHidden()
    {
        if (m_count == 0)
        {
            return this;
        }

        Step[] steps = new Step[MaxSteps];
        for (int i = 0; i < m_count; i++)
        {
            steps[i] = m_steps![i];
        }

        steps[m_count - 1] = steps[m_count - 1] with { Hidden = true };
        return new Finder(steps, m_count);
    }

    /// What it finds under `root`, in document order, added to `outNodes`.
    public void All(Node root, List<Node> outNodes)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outNodes);

        Node within = root;
        List<Node> found = [];
        for (int i = 0; i < m_count; i++)
        {
            found.Clear();
            Run(m_steps![i], within, found);
            if (i + 1 < m_count)
            {
                if (found.Count == 0)
                {
                    return;
                }

                within = found[0];
            }
        }

        outNodes.AddRange(found);
    }

    /// How a failure names it ("selector #ok within text=Settings").
    public string Describe()
    {
        StringBuilder text = new StringBuilder();
        for (int i = m_count - 1; i >= 0; i--)
        {
            Step step = m_steps![i];
            _ = text.Append(
                (step.What == Kind.Selector)
                    ? "selector "
                    : ((step.What == Kind.Text) ? "text=" : "text~="));
            _ = text.Append(step.Pattern);
            if (step.Hidden)
            {
                _ = text.Append(" (hidden too)");
            }

            if (i > 0)
            {
                _ = text.Append(" within ");
            }
        }

        return text.ToString();
    }

    public bool Equals(Finder other)
    {
        if (m_count != other.m_count)
        {
            return false;
        }

        for (int i = 0; i < m_count; i++)
        {
            if (!m_steps![i].Equals(other.m_steps![i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => (obj is Finder other) && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = default;
        for (int i = 0; i < m_count; i++)
        {
            hash.Add(m_steps![i]);
        }

        return hash.ToHashCode();
    }

    private static bool Holds(string text, string part) =>
        text.Contains(part, StringComparison.Ordinal);

    // The by-text walk: `node` and what it holds, the outermost match of each branch.
    private static void Walk(Step step, Node node, bool matchedAbove, List<Node> outNodes)
    {
        string text = Aiming.TextOf(node);
        bool match = (step.What == Kind.Text)
            ? string.Equals(text, step.Pattern, StringComparison.Ordinal)
            : ((text.Length != 0) && Holds(text, step.Pattern));
        if (match && !matchedAbove)
        {
            outNodes.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Walk(step, child, matchedAbove || match, outNodes);
            }
        }
    }

    private static void Run(Step step, Node scope, List<Node> outNodes)
    {
        int start = outNodes.Count;
        if (step.What == Kind.Selector)
        {
            Queries.Query(scope, step.Pattern, outNodes);
        }
        else
        {
            Walk(step, scope, false, outNodes);
        }

        if (step.Hidden)
        {
            return;
        }

        for (int i = outNodes.Count - 1; i >= start; i--)
        {
            if (!outNodes[i].IsTreeVisible)
            {
                outNodes.RemoveAt(i);
            }
        }
    }

    private readonly record struct Step(Kind What, string Pattern, bool Hidden = false);
}

/// How a picture compares with its reference.
public struct ImageComparison
{
    public bool SameSize = false;

    /// Pixels with a channel past the tolerance.
    public ulong Differing = 0;

    public ulong Pixels = 0;

    /// The largest channel difference anywhere.
    public uint LargestDelta = 0;

    public bool Matches = false;

    public ImageComparison()
    {
    }
}

public static class Pictures
{
    /// Compares `picture` with `reference` (both RGBA8): they match when they are the same size
    /// and every channel is within `tolerance` on all but `allowedShare` of the pixels. `diff`,
    /// when given, is made a picture of the difference: the reference faded to grey, the differing
    /// pixels red.
    ///
    /// Diligent.Imaging.Image is written out, as the Beef wrote Sedulous.Image.Image: the GUI has
    /// an Image widget of its own and this namespace sits inside the GUI's.
    public static ImageComparison CompareImages(ImageData picture, ImageData reference,
        uint tolerance = 8, double allowedShare = 0.001, Diligent.Imaging.Image? diff = null)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(reference);

        ImageComparison outcome = new ImageComparison
        {
            SameSize = (picture.Width == reference.Width)
                && (picture.Height == reference.Height)
                && (picture.Format == PixelFormat.RGBA8)
                && (reference.Format == PixelFormat.RGBA8),
        };

        if (!outcome.SameSize)
        {
            return outcome;
        }

        outcome.Pixels = (ulong)picture.Width * reference.Height;
        Span<byte> a = picture.PixelData;
        Span<byte> b = reference.PixelData;
        byte[]? picturedDiff = (diff != null) ? new byte[a.Length] : null;
        for (int i = 0; i + 3 < a.Length; i += 4)
        {
            uint delta = 0;
            for (int c = 0; c < 4; c++)
            {
                int d = a[i + c] - b[i + c];
                delta = System.Math.Max(delta, (uint)((d < 0) ? -d : d));
            }

            outcome.LargestDelta = System.Math.Max(outcome.LargestDelta, delta);
            bool differs = delta > tolerance;
            if (differs)
            {
                outcome.Differing++;
            }

            if (picturedDiff != null)
            {
                byte grey = (byte)((((uint)b[i] + b[i + 1] + b[i + 2]) / 9) + 40);
                picturedDiff[i] = differs ? (byte)255 : grey;
                picturedDiff[i + 1] = differs ? (byte)0 : grey;
                picturedDiff[i + 2] = differs ? (byte)0 : grey;
                picturedDiff[i + 3] = 255;
            }
        }

        outcome.Matches = outcome.Differing <= allowedShare * outcome.Pixels;
        if ((diff != null) && (picturedDiff != null))
        {
            diff.ReplaceData(picture.Width, picture.Height, PixelFormat.RGBA8, picturedDiff);
        }

        return outcome;
    }
}
