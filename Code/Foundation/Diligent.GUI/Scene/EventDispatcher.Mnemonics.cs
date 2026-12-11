namespace Diligent.GUI;

// Access keys: the letters a widget's `&File` marks, underlined while they are shown and matched
// when Alt is held with one.
//
// WHETHER THEY SHOW IS ONE BOOLEAN READ FROM TWO, and both have to be watched: Alt being held, or
// a platform that underlines them always. Each setter compares the COMBINED answer before and
// after, so turning on "always" while Alt is already held redraws nothing.
//
// THE REDRAW WALKS THE TREE AND THE POPUPS, marking from the first node with a mnemonic downward
// rather than only that node: a label's access key is drawn by the label, but a button's is drawn
// by the label inside it, so the subtree under a marked node has to be invalidated too.

public partial class EventDispatcher
{
    /// Whether access keys are underlined now: while Alt is held, or always.
    public bool AreMnemonicsShown => m_mnemonicsAlways || m_altHeld;

    /// Underlines access keys always, not only while Alt is held, as some platforms do.
    public bool MnemonicsAlwaysShown
    {
        get => m_mnemonicsAlways;
        set
        {
            if (value == m_mnemonicsAlways)
            {
                return;
            }

            bool was = AreMnemonicsShown;
            m_mnemonicsAlways = value;
            if (was != AreMnemonicsShown)
            {
                RedrawMnemonics();
            }
        }
    }

    /// The chord that frees a focus capturing every key: Shift+F1 by default, as a game in an
    /// editor's panel offers it.
    public Keystroke CaptureRelease
    {
        get => m_captureRelease;
        set => m_captureRelease = value;
    }

    private void SetAltHeld(bool held)
    {
        if (held == m_altHeld)
        {
            return;
        }

        bool was = AreMnemonicsShown;
        m_altHeld = held;
        if (was != AreMnemonicsShown)
        {
            RedrawMnemonics();
        }
    }

    /// What draws an access key draws again, it and its parts, in the tree and its popups.
    private void RedrawMnemonics()
    {
        EventDispatcherDetail.RedrawMnemonicsIn(m_root, false);
        foreach (PopupEntry entry in m_popups)
        {
            EventDispatcherDetail.RedrawMnemonicsIn(entry.Popup, false);
        }
    }
}

internal static partial class EventDispatcherDetail
{
    /// Invalidates everything from the first node carrying a mnemonic downward. See the file
    /// comment on why the subtree goes too.
    public static void RedrawMnemonicsIn(Node? node, bool marked)
    {
        if (node == null)
        {
            return;
        }

        bool here = marked || (node.Mnemonic != 0);
        if (here)
        {
            node.Invalidate();
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            RedrawMnemonicsIn(node.GetChildAt(i), here);
        }
    }

    /// The first shown, enabled node marked `key` from `node` down, in pre-order, or null.
    public static Node? FindMnemonic(Node? node, uint key)
    {
        if ((node == null) || !node.Visible || !node.Displayed || !node.IsTreeEnabled)
        {
            return null;
        }

        if (node.Mnemonic == key)
        {
            return node;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? found = FindMnemonic(node.GetChildAt(i), key);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
