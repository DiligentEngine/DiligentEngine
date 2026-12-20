using System;
using System.Text;
using Diligent.GUI;

namespace Diligent.Editor.TestSupport;

/// A clipboard the cases read back. The Beef called it LauncherClipboard, where the launcher's
/// suite declared it; it is its own file here because several suites copy text.
public sealed class TestClipboard : IClipboard
{
    public string Held { get; set; } = string.Empty;

    public bool HasText => Held.Length != 0;

    public void GetText(StringBuilder outText) => outText.Append(Held);

    public void SetText(ReadOnlySpan<char> text) => Held = new string(text);
}
