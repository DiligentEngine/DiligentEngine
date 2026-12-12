using System;
using Diligent.Editor.Core;

namespace Diligent.Editor.Materials;

/// One undo step of the material page: the source's binary snapshot before and after, coalesced per
/// row so a slider scrub is one step.
public sealed class EditMaterialCommand : EditorCommand
{
    /// Borrowed.
    private readonly MaterialEditorPage m_page;

    private readonly string m_mergeKey;
    private readonly byte[] m_before;
    private byte[] m_after;

    public EditMaterialCommand(MaterialEditorPage page, string mergeKey, byte[] before,
        byte[] after)
    {
        m_page = page;
        m_mergeKey = mergeKey;
        m_before = before;
        m_after = after;
    }

    public override string TypeId => "edit_material";

    public override bool Execute()
    {
        m_page.ApplySourceBlob(m_after);
        return true;
    }

    public override void Undo() => m_page.ApplySourceBlob(m_before);

    public override bool MergeInto(EditorCommand previous)
    {
        if (previous is not EditMaterialCommand prev
            || !ReferenceEquals(prev.m_page, m_page) || (prev.m_mergeKey != m_mergeKey))
        {
            return false;
        }

        prev.m_after = m_after;
        return true;
    }
}
