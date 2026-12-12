using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// A scene system's settings block, named by its type.
///
/// The values a row shows are the ones in effect: a profile's while the block's source is a
/// profile, the scene's own otherwise. A [SceneOnly] field's rows read the scene's own block
/// through SceneOnlyTarget. An edit is routed by the edit context, field by field.
public sealed class SettingsTarget : InspectorTarget
{
    private SettingsTarget? m_sceneOnlyTarget;

    public SettingsTarget(SceneEditContext edit, Type settingsType, bool sceneOnly = false)
        : base(edit)
    {
        Type = settingsType;
        SceneOnly = sceneOnly;
    }

    public Type Type { get; }

    public bool SceneOnly { get; }

    public override Type TargetType => Type;

    public override object? Instance => Edit.SettingsValues(Type, SceneOnly);

    public override InspectorTarget SceneOnlyTarget
    {
        get
        {
            if (SceneOnly)
            {
                return this;
            }

            m_sceneOnlyTarget ??= new SettingsTarget(Edit, Type, true);
            return m_sceneOnlyTarget;
        }
    }

    public override void SetProperty(string field, object? value) =>
        Edit.SetSceneSettingProperty(Type, field, value);

    /// A settings block holds no entity references.
    public override void SetEntityRef(string field, Guid target)
    {
    }

    /// Mutates the scene's own block: the blocks that take a profile's values have no field edited
    /// this way.
    public override void Mutate(Action<object> mutate, string mergeKey)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        SceneSystem? system = Edit.FindSystemBySettingsType(Type);
        object? live = system?.Settings;
        if ((system == null) || (live == null))
        {
            return;
        }

        List<byte> before = [];
        SceneSettingsBlock.Capture(system, before);
        mutate(live);

        List<byte> after = [];
        SceneSettingsBlock.Capture(system, after);
        _ = SceneSettingsBlock.Apply(system, before);
        _ = Edit.ApplySceneSettingsBlock(Type, after);
    }
}
