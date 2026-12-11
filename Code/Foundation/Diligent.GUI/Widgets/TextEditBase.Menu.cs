using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// A text field's context menu: cut, copy, paste and select all.
//
// IT IS BUILT ON FIRST USE, NOT IN THE CONSTRUCTOR, because most fields are never right-clicked
// and a menu is four widgets and a popup entry. The items are then kept, so a second open only
// refreshes them.
//
// EVERY ITEM IS LIT ONLY WHERE IT WOULD DO SOMETHING, and each has its own test: cut needs a
// selection the model allows copying AND a writable field, copy needs only the selection, paste
// needs a writable field and text on the clipboard, and select all needs any text at all. A menu
// that offered paste with an empty clipboard would be worse than no menu.
//
// THE SHORTCUTS ARE READ FROM THE KEYMAP AT EVERY OPEN, not written into the labels, and they are
// read in THIS FIELD'S OWN key contexts. A game that rebinds cut sees the new keys here, and a
// binding that exists but not in the `textinput` context is correctly not shown, because it would
// not work here.
//
// THE LABELS ARE TRANSLATED THROUGH A BINDING rather than looked up once, so a GUI whose language
// changes while the menu exists relabels it. The English text is the fallback for a table that
// does not have the key.

public abstract partial class TextEditBase
{
    /// Cut, copy, paste and select all; its child while open.
    private Menu? m_editMenu;

    /// Not owned: the menu's.
    private readonly List<MenuItem> m_contextItems = [];

    /// Its context menu, built on first use.
    public Menu? ContextMenu => m_editMenu;

    /// Cut, copy, paste and select all, at the event's place, lit where they would do something.
    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;

        if (m_editMenu == null)
        {
            // Built on first use. See the file comment.
            m_editMenu = new Menu();
            m_editMenu.SetAutoWidth(true);
            AddEditItem("Cut", "gui.cut", TextEditCommand.Cut);
            AddEditItem("Copy", "gui.copy", TextEditCommand.Copy);
            AddEditItem("Paste", "gui.paste", TextEditCommand.Paste);
            m_editMenu.AddSeparator();
            AddEditItem("Select all", "gui.select-all", TextEditCommand.SelectAll);
        }

        // Each item's own test. See the file comment.
        bool selected = HasSelection && m_model.CopyAllowed;
        IClipboard? clipboard = Clipboard;
        m_contextItems[0].Enabled = selected && !IsReadOnly;
        m_contextItems[1].Enabled = selected;
        m_contextItems[2].Enabled = !IsReadOnly && (clipboard != null) && clipboard.HasText;
        m_contextItems[3].Enabled = m_model.Text.Length != 0;

        // The keys the GUI binds to each command, in this field's own contexts. See the file
        // comment.
        TextEditCommand[] commands =
        [
            TextEditCommand.Cut,
            TextEditCommand.Copy,
            TextEditCommand.Paste,
            TextEditCommand.SelectAll,
        ];

        SceneRoot? scene = SceneRoot;
        if (scene != null)
        {
            List<KeyContextLayer> contexts = [];
            SceneRoot.KeyContextsAt(this, contexts);

            StringBuilder shortcut = new StringBuilder();
            for (int i = 0; i < m_contextItems.Count; i++)
            {
                shortcut.Clear();
                scene.Context.Keymap.ShortcutText(
                    TextEditModel.CommandName(commands[i]),
                    contexts.ToArray(),
                    shortcut);

                m_contextItems[i].Shortcut = shortcut.ToString();
            }
        }

        Node? root = RootNode;
        m_editMenu.Open(this,
            (root != null) ? root.ConvertToNodeSpace(e.Position) : e.Position);
    }

    /// An edit item, its label translated where the GUI's tables have the key, else the English
    /// text. See the file comment.
    private void AddEditItem(ReadOnlySpan<char> label, ReadOnlySpan<char> key,
        TextEditCommand command)
    {
        string text = label.ToString();
        MenuItem item = m_editMenu!.AddItem(text, () => RunEdit(command));
        item.BindTranslation("text", key, null, null, default, text);
        m_contextItems.Add(item);
    }
}
