using System;
using System.Text;

namespace Diligent.GUI.Tests;

/// What the text tests share.
///
/// Half of the Beef's TextFixtures: the comparison and the clipboard, which the suites ported so
/// far need. The other half loads the bundled fonts through a TrueType font service, and comes
/// over with the bidi suite that is the first thing to need a real font; TextFixtures.bf keeps
/// those members until then, and these two must not be ported again.
internal static class TextFixtures
{
    /// Within a relative epsilon, scaled by one plus the larger magnitude. The Beef took this
    /// from doctest's Approx, which the C++ engine's text tests compared with.
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));
}

/// A clipboard in memory.
internal sealed class TestClipboard : IClipboard
{
    public string Text { get; set; } = string.Empty;

    public bool HasText => Text.Length != 0;

    public void GetText(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);
        outText.Append(Text);
    }

    public void SetText(ReadOnlySpan<char> text) => Text = new string(text);
}
