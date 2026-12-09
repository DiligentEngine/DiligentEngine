using System;
using System.Text;

namespace Diligent.GUI;

/// The GUI core's abstract system clipboard. Text widgets cut, copy and paste through it, so the
/// core stays platform agnostic, like the platform text input (IME) seam. The concrete one lives
/// in the GUI.Shell bridge (ShellClipboard, over the shell's clipboard); tests supply a trivial
/// in-memory one. The dispatcher holds a non-owning reference a widget reaches through
/// EventDispatcher.Clipboard, which may be null (then cut, copy and paste do nothing).
///
/// GetText appends to a StringBuilder where the Beef appended to a `String` the caller owned.
/// That is the same arrangement, and the same one FrameStats.Describe uses: the caller's buffer,
/// filled rather than returned, so reading the clipboard twice need not allocate twice.
public interface IClipboard
{
    /// True if the clipboard holds text.
    bool HasText { get; }

    /// Appends the clipboard's text (nothing if none).
    void GetText(StringBuilder outText);

    /// Replaces the clipboard's text.
    void SetText(ReadOnlySpan<char> text);
}
