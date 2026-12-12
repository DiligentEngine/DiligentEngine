using System.Collections.Generic;
using Diligent.Editor.Core;

namespace Diligent.Editor.Generic;

/// One undo step of the generic page: the whole object's binary snapshot before and after,
/// coalesced per field so a scrub is one step.
internal sealed class EditGenericCommand : EditorCommand
{
    /// Borrowed.
    private readonly GenericAssetEditorPage m_page;

    private readonly string m_mergeKey;
    private readonly List<byte> m_before = [];
    private readonly List<byte> m_after = [];

    internal EditGenericCommand(GenericAssetEditorPage page, string mergeKey,
        IReadOnlyList<byte> before, IReadOnlyList<byte> after)
    {
        m_page = page;
        m_mergeKey = mergeKey;
        m_before.AddRange(before);
        m_after.AddRange(after);
    }

    public override string TypeId => "edit_generic_asset";

    public override bool Execute()
    {
        m_page.ApplyBlob(m_after);
        return true;
    }

    public override void Undo() => m_page.ApplyBlob(m_before);

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not EditGenericCommand prev) || !ReferenceEquals(prev.m_page, m_page)
            || (prev.m_mergeKey != m_mergeKey))
        {
            return false;
        }

        prev.m_after.Clear();
        prev.m_after.AddRange(m_after);
        return true;
    }
}
