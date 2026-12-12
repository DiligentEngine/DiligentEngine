using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Resource;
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
        Justification = "Writes a settings block's field by reflection; the editor is not "
        + "trimmed.")]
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
        Justification = "Writes a settings block's field by reflection; the editor is not "
        + "trimmed.")]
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

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a settings block's field by name; the editor is not trimmed.")]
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

/// Points a settings block's reference-shaped field at another resource and rebinds it.
///
/// THE BEEF'S WAS GENERIC over the Ref's T, which named the field's type at the call; the port's
/// ReferenceShape works on the boxed reference, so one command serves every T.
public sealed class SetSceneSettingRefCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Type m_settingsType;
    private readonly string m_property;
    private readonly Guid m_new;
    private readonly ResourceManager? m_resources;
    private Guid m_old;
    private bool m_hasOld;

    /// Where the edit lands (SettingsEditProfile), fixed when it first applies.
    private Guid m_profile;
    private bool m_routed;

    public SetSceneSettingRefCommand(SceneEditContext ctx, Type settingsType, string property,
        Guid value, ResourceManager? resources)
    {
        m_ctx = ctx;
        m_settingsType = settingsType;
        m_property = property;
        m_new = value;
        m_resources = resources;
    }

    public override string TypeId => "set_scene_setting_ref";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a settings block's field by reflection; the editor is not "
        + "trimmed.")]
    public override bool Execute()
    {
        if (!Resolve(out object? settings, out FieldInfo? field))
        {
            return false;
        }

        object? reference = field!.GetValue(settings);
        if (!m_hasOld)
        {
            Result<Guid> old = ReferenceShape.Id(reference);
            if (!old.IsOk)
            {
                return false;
            }

            m_old = old.Value;
            m_hasOld = true;
        }

        if (!ReferenceShape.Assign(reference, m_new, m_resources).IsOk)
        {
            return false;
        }

        field.SetValue(settings, reference);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a settings block's field by reflection; the editor is not "
        + "trimmed.")]
    public override void Undo()
    {
        if (!Resolve(out object? settings, out FieldInfo? field))
        {
            return;
        }

        object? reference = field!.GetValue(settings);
        if (!ReferenceShape.Assign(reference, m_old, m_resources).IsOk)
        {
            return;
        }

        field.SetValue(settings, reference);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a settings block's field by name; the editor is not trimmed.")]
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

        FieldInfo? field = ComponentFieldAccess.FindField(m_settingsType, m_property);
        if ((field == null) || !ReferenceShape.Is(field.FieldType))
        {
            return false;
        }

        outField = field;
        return true;
    }
}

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
