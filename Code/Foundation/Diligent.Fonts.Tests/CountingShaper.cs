namespace Diligent.Fonts.Tests;

using System;
using System.Collections.Generic;

/// A shaper that records how many codepoints the reachable-glyph sweep offered it, and whether it
/// was released. Everything else it inherits.
public sealed class CountingShaper : LineShaper, IDisposable
{
    public override void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
        List<int> outGlyphs) => outGlyphs.Add(codepoints.Length);

    public void Dispose() => Disposed = true;
}
