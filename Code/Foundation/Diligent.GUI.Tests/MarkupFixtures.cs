using System;
using System.Collections.Generic;

namespace Diligent.GUI.Tests;

/// What the markup tests share.
///
/// THIS FIXTURE, NOT THE LOADER, IS WHAT THE MARKUP CASES WERE WAITING FOR. Several suites ported
/// earlier say a case is "held back on the markup loader"; the loader was ported all along and
/// this file was not, which is a different thing and a smaller one. PORT_STATUS says so.
internal static class MarkupFixtures
{
    /// `markup` inflated from every registered element type (the GUI's own registered first); null
    /// when it does not load.
    public static Node? Load(ReadOnlySpan<char> markup)
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        return loader.LoadFromString(markup);
    }

    /// The widget in `node`'s subtree (`node` first, depth first) whose id is `id`, or null.
    public static Node? Find(Node node, ReadOnlySpan<char> id)
    {
        ArgumentNullException.ThrowIfNull(node);

        if ((node is UIWidget w) && id.Equals(w.Id, StringComparison.Ordinal))
        {
            return node;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            Node? found = Find(child, id);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// Whether `text` holds `part`.
    public static bool Has(ReadOnlySpan<char> text, ReadOnlySpan<char> part) =>
        MarkupLoader.FindFrom(text, part, 0) < text.Length;

    /// Whether one of `all` says `part`.
    public static bool Says(List<GuiDiagnostic> all, ReadOnlySpan<char> part)
    {
        ArgumentNullException.ThrowIfNull(all);

        foreach (GuiDiagnostic d in all)
        {
            if (Has(d.Message, part))
            {
                return true;
            }
        }

        return false;
    }
}
