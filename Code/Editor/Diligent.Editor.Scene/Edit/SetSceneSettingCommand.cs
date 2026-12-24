using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Sets one reflected field of a system's settings block. Merges like a scrub: consecutive sets of
/// one field are one undo step.
///
/// The Beef wrote through the block's address; a C# block is an OBJECT the system hands out
/// (SceneSystem.Settings, EffectiveSettings), so the write is a reflected field write on it and no
/// raw integer face is needed.
public sealed class SetSceneSettingCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Type m_settingsType;
    private readonly string m_property;
    private object? m_new;
    private object? m_old;
    private bool m_hasOld;

    /// Where the edit lands (SettingsEditProfile), fixed when it first applies so an undo returns
    /// it to the same place.
    private Guid m_profile;
    private bool m_routed;

    public SetSceneSettingCommand(SceneEditContext ctx, Type settingsType, string property,
        object? value)
    {
        m_ctx = ctx;
        m_settingsType = settingsType;
        m_property = property;
        m_new = value;
    }

    public override string TypeId => "set_scene_setting";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SetSceneSettingCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool Execute()
    {
        if (!Resolve(out object? settings, out FieldInfo? field))
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_old = field!.GetValue(settings);
            m_hasOld = true;
        }

        if ((m_new != null) && !field!.FieldType.IsInstanceOfType(m_new))
        {
            return false;
        }

        field!.SetValue(settings, m_new);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SetSceneSettingCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void Undo()
    {
        if (!Resolve(out object? settings, out FieldInfo? field))
        {
            return;
        }

        field!.SetValue(settings, m_old);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not SetSceneSettingCommand prev)
            || (prev.m_settingsType != m_settingsType) || (prev.m_profile != m_profile)
            || (prev.m_property != m_property))
        {
            return false;
        }

        prev.m_new = m_new;
        m_new = null;
        return true;
    }

    [RequiresUnreferencedCode("Reaches ComponentFieldAccess.FindField, which reflects; see open question 6.")]
    private bool Resolve(out object? outSettings, out FieldInfo? outField)
    {
        outField = null;
        if (!m_routed)
        {
            m_profile = m_ctx.SettingsEditProfile(m_settingsType, m_property);
            m_routed = true;
        }

        outSettings = m_ctx.SettingsEditTarget(m_settingsType, m_profile);
        if (outSettings == null)
        {
            return false;
        }

        outField = ComponentFieldAccess.FindField(m_settingsType, m_property);
        return outField != null;
    }
}
