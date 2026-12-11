using System;
using System.Text;

namespace Diligent.GUI;

/// Adapts the platform shell's process global text clipboard to the GUI core's abstract IClipboard
/// seam. The app constructs one over its shell and hands it to the dispatcher once
/// (dispatcher.Clipboard = clipboard); TextField cut, copy and paste then reach the OS clipboard
/// with no further wiring. Mirrors how the null shell's in memory clipboard backs headless tests.
/// The shell is borrowed.
public sealed class ShellClipboard : IClipboard
{
    private readonly Diligent.Shell.IShell? m_shell;

    public ShellClipboard(Diligent.Shell.IShell? shell)
    {
        m_shell = shell;
    }

    public bool HasText => (m_shell != null) && m_shell.HasClipboardText;

    public void GetText(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (m_shell == null)
        {
            return;
        }

        // WHERE THE BEEF WENT THROUGH A COPY, because a shell may replace the string it is handed
        // and this appends, the C# shell RETURNS its text and there is nothing to copy.
        _ = outText.Append(m_shell.GetClipboardText());
    }

    public void SetText(ReadOnlySpan<char> text) => m_shell?.SetClipboardText(text.ToString());
}
