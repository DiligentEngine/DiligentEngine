using System.Text;

namespace Diligent.GUI;

// Editing a cell in place, through one TextField the view keeps and moves.
//
// ONE EDITOR, MADE ONCE AND REPARENTED. The field is built on the first edit and then moved into
// whichever row is being edited, rather than one per row: a row is pooled and reused, so an editor
// living in a row would be reused for the wrong item.
//
// THE MODEL HAS THE LAST WORD ON A COMMIT, and the hook gets the first. The value is taken only
// when the commit hook allows it AND the model takes it; a refusal marks the editor `.invalid` and
// keeps it open, so EndEdit RETURNS FALSE and the caller must not assume the edit is over. That is
// why BeginEdit bails when an edit in progress refuses to end, and why the focus-lost handler
// cancels after a refused commit rather than leaving the editor stranded.
//
// LOSING FOCUS COMMITS IF IT MAY, AND CANCELS IF IT MAY NOT. Clicking away from a half-typed
// value should not trap the reader in a field they cannot leave.
//
// THE VIEW TAKES THE FOCUS BACK when the editor had it, so the keys keep working on the list after
// an edit ends; without that, focus would be left on a hidden field.
//
// A SET OF DELEGATES RATHER THAN ONE EVENT, and no ownership to transfer: the Beef deleted the old
// hook on each setter because it owned the delegate. The collector covers that, so the setters are
// plain assignments and nothing is stranded if a caller sets one twice.

public abstract partial class ItemView
{
    public bool IsEditing => m_editing;

    public TextField? Editor => m_editor;

    /// May refuse to start an edit.
    public void SetOnEditBegin(EditHook? hook) => m_onEditBegin = hook;

    /// May refuse a value, keeping the edit open and marked `.invalid`; otherwise the model's
    /// SetData decides.
    public void SetOnEditCommit(EditCommitHook? hook) => m_onEditCommit = hook;

    public void SetOnEditCancel(EditCancelHook? hook) => m_onEditCancel = hook;

    /// Edits `item` in place, `column` for a table, if its model cell is editable and the begin
    /// hook allows; false otherwise.
    public bool BeginEdit(int item, int column = 0)
    {
        if ((m_model == null) || (item < 0) || (item >= ItemCount()))
        {
            return false;
        }

        ModelIndex index = ItemToModelIndex(item);
        index.Column = column;
        if (!m_model.IsEditable(index)
            || ((m_onEditBegin != null) && !m_onEditBegin(index)))
        {
            return false;
        }

        // An edit that refuses to end keeps this one from starting. See the file comment.
        if (m_editing && !EndEdit(true))
        {
            return false;
        }

        ScrollToItem(item);
        Realize();
        ItemRow? row = RowForItem(item);
        if (row == null)
        {
            return false;
        }

        if (m_editor == null)
        {
            m_editor = new TextField();
            m_editor.AddClass("editor");
            m_editor.SetOnSubmit(text => EndEdit(true));
            m_editor.AddEventListener(EventType.FocusLost, e =>
            {
                // Focus went elsewhere: committed if it may be, else put back.
                if (m_editing && !EndEdit(true))
                {
                    EndEdit(false);
                }
            });
        }

        m_editing = true;
        m_editId = ItemIdAt(item);
        m_editColumn = column;
        row.AddChild(m_editor);
        ShareTextStyle(m_editor);
        m_editor.RemoveClass("invalid");

        StringBuilder text = new StringBuilder();
        m_model.Data(index).AppendTo(text);
        m_editor.Text = text.ToString();
        m_editor.Displayed = true;
        m_editor.Model.SelectAll();
        m_editor.Arrange(EditRect(row, column));
        m_editor.RequestFocus();
        return true;
    }

    /// Ends an edit, committing when the commit hook and the model take it, or cancelling. False
    /// when the value was refused and it is still editing.
    public bool EndEdit(bool commit)
    {
        if (!m_editing)
        {
            return true;
        }

        int item = ItemOfId(m_editId);
        // new, not default: see TreeView's Reflatten.
        ModelIndex index = (item >= 0) ? ItemToModelIndex(item) : new ModelIndex();
        index.Column = m_editColumn;

        if (commit && index.IsValid)
        {
            string text = m_editor!.Text;
            bool taken = ((m_onEditCommit == null) || m_onEditCommit(index, text))
                && m_model!.SetData(index, new Variant(text));
            if (!taken)
            {
                m_editor.AddClass("invalid");
                return false;
            }
        }
        else if (!commit && (m_onEditCancel != null) && index.IsValid)
        {
            m_onEditCancel(index);
        }

        m_editing = false;
        m_editId = IModel.NoItem;
        bool hadFocus = m_editor!.IsFocused;
        m_editor.Displayed = false;
        if (hadFocus)
        {
            // The view keeps the focus the editor had.
            RequestFocus();
        }

        return true;
    }
}
