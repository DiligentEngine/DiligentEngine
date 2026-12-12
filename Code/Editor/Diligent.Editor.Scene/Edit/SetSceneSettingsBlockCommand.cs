using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Replaces a whole settings block from its serialized form: the old bytes are captured on the
/// first Execute and undo reads them back through the same versioned payload.
public sealed class SetSceneSettingsBlockCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Type m_settingsType;
    private readonly List<byte> m_new;
    private readonly List<byte> m_old = [];

    /// TAKES `newBlob`.
    public SetSceneSettingsBlockCommand(SceneEditContext ctx, Type settingsType,
        List<byte> newBlob)
    {
        m_ctx = ctx;
        m_settingsType = settingsType;
        m_new = newBlob;
    }

    public override string TypeId => "set_scene_settings_block";

    public override bool Execute()
    {
        SceneSystem? system = m_ctx.FindSystemBySettingsType(m_settingsType);
        if (system == null)
        {
            return false;
        }

        if (m_old.Count == 0)
        {
            SceneSettingsBlock.Capture(system, m_old);
        }

        bool applied = SceneSettingsBlock.Apply(system, m_new);

        // The block's references (a profile) bind.
        m_ctx.ResolveRestoredResources();
        return applied;
    }

    public override void Undo()
    {
        SceneSystem? system = m_ctx.FindSystemBySettingsType(m_settingsType);
        if (system != null)
        {
            _ = SceneSettingsBlock.Apply(system, m_old);
            m_ctx.ResolveRestoredResources();
        }
    }
}
