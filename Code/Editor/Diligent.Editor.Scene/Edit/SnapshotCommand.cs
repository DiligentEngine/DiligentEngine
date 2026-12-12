using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Editor.Core;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// A change no finer command describes (reverting a prefab instance, applying one to its prefab),
/// run as one step between two snapshots of the whole scene: Undo restores the one before, Redo the
/// one after, each in place (guids kept, so the selection and the pages' references hold).
///
/// The change runs once, on the first Execute, and is not kept. `undone` and `redone` run after a
/// restore to put back what lives outside the scene (the prefab asset).
public sealed class SnapshotCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly string m_typeId;
    private readonly System.Action? m_undone;
    private readonly System.Action? m_redone;

    /// For the first Execute only.
    private Func<bool>? m_change;
    private SceneSnapshot? m_before;
    private SceneSnapshot? m_after;

    public SnapshotCommand(SceneEditContext ctx, string typeId, Func<bool>? change,
        System.Action? undone, System.Action? redone)
    {
        m_ctx = ctx;
        m_typeId = typeId;
        m_change = change;
        m_undone = undone;
        m_redone = redone;
    }

    public override string TypeId => m_typeId;

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        if (m_after != null)
        {
            // Redo.
            Restore(m_after);
            m_redone?.Invoke();
            return true;
        }

        if (m_change == null)
        {
            return false;
        }

        Func<bool> change = m_change;
        m_change = null;
        m_before = SceneSnapshot.Capture(scene);
        if ((m_before == null) || !change())
        {
            return false;
        }

        m_after = SceneSnapshot.Capture(scene);
        return m_after != null;
    }

    public override void Undo()
    {
        if (m_before != null)
        {
            Restore(m_before);
        }

        m_undone?.Invoke();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Resolving a kept prefab override remaps its entity references by "
        + "reflection; the editor is not trimmed.")]
    private void Restore(SceneSnapshot snapshot)
    {
        _ = snapshot.Restore(m_ctx.Scene);
        m_ctx.ResolveRestoredResources();
    }
}
