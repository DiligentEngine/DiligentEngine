using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Editor.Core;
using Diligent.Resource;

namespace Diligent.Editor.Scene;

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

    public override bool Execute()
    {
        if (!Resolve(out object? settings, out FieldAccessor? field))
        {
            return false;
        }

        object? reference = field.GetBoxed(settings);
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

        _ = field.SetBoxed(settings, reference);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
        return true;
    }

    public override void Undo()
    {
        if (!Resolve(out object? settings, out FieldAccessor? field))
        {
            return;
        }

        object? reference = field.GetBoxed(settings);
        if (!ReferenceShape.Assign(reference, m_old, m_resources).IsOk)
        {
            return;
        }

        _ = field.SetBoxed(settings, reference);
        m_ctx.NoteSettingsProfileEdited(m_settingsType, m_profile);
    }

    private bool Resolve([NotNullWhen(true)] out object? outSettings,
        [NotNullWhen(true)] out FieldAccessor? outField)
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

        FieldAccessor? field = ComponentFieldAccess.FindField(m_settingsType, m_property);
        if ((field == null) || !ReferenceShape.Is(field.FieldType))
        {
            return false;
        }

        outField = field;
        return true;
    }
}
