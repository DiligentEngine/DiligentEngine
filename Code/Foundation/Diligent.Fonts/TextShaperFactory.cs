using System;
using System.Collections.Generic;

namespace Diligent.Fonts;

/// The process-wide choice of text shaper: a backend registers how to make one, the one registered
/// last wins (a fuller shaper over the basic one), and font services ask here for the shaper each
/// font gets. Null with none registered: the service uses its own default.
public static class TextShaperFactory
{
    private static readonly List<Func<ITextShaper>> Creators = [];

    public static int Count => Creators.Count;

    /// Not thread-safe: register before shaping starts on other threads. Registering the newest
    /// again changes nothing.
    ///
    /// The Beef's `function ITextShaper()` is a raw function pointer, which compares by address.
    /// A `Func` compares by its target and its method, so a creator registered as the same static
    /// method is recognised as the same creator; a closure over different state is not, which is
    /// what a caller of Unregister would mean anyway.
    public static void Register(Func<ITextShaper>? creator)
    {
        if ((creator is null) || ((Creators.Count > 0) && Creators[^1].Equals(creator)))
        {
            return;
        }

        Unregister(creator);
        Creators.Add(creator);
    }

    public static void Unregister(Func<ITextShaper> creator) => Creators.Remove(creator);

    /// A new shaper from the backend registered last, which the caller owns; null when none is.
    public static ITextShaper? Create()
    {
        if (Creators.Count == 0)
        {
            return null;
        }

        Func<ITextShaper> creator = Creators[^1];
        return creator();
    }

    /// The glyphs shaping `options`' codepoint range can reach beyond the range's own, asked of the
    /// registered shaper (none registered, or a one-to-one shaper: none). What bakers add, so a
    /// ligature or a joined form the shaper produces has its place in the atlas.
    public static void ReachableGlyphs(IFont font, FontLoadOptions options, List<int> outGlyphs)
    {
        outGlyphs.Clear();
        ITextShaper? shaper = Create();
        if (shaper is null)
        {
            return;
        }

        try
        {
            // An inverted range is no range at all, which the Beef's loop simply never entered.
            int count = (options.CharacterCount > 0) ? options.CharacterCount : 0;
            int[] codepoints = new int[count];
            for (int i = 0; i < codepoints.Length; i++)
            {
                codepoints[i] = options.FirstCodepoint + i;
            }

            shaper.CollectReachableGlyphs(font, codepoints, outGlyphs);
        }
        finally
        {
            (shaper as IDisposable)?.Dispose();
        }
    }
}
