using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Pipeline.Core;
using Diligent.Render.Pipeline;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// A scene settings block whose values can come from a shared profile asset (the render profiles):
/// making a profile from a block's values, and writing a profile's values back to its asset.
/// Nothing here names a block or a profile type: the block answers its profile's product
/// (SceneSystem.SettingsProfileType), the editor's join of factories and builders answers the asset
/// type that makes it, and the asset takes the values through SettingsProfileAsset.
public static class SettingsProfiles
{
    /// The creator that makes `system`'s profile asset, or null: no profile, or no creator.
    public static AssetCreator? CreatorFor(EditorContext context, SceneSystem system)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(system);

        Type? product = system.SettingsProfileType;
        if ((product == null) || (context.SourceAssetTypesOf == null))
        {
            return null;
        }

        List<Type> assets = [];
        context.SourceAssetTypesOf(product, assets);
        foreach (Type asset in assets)
        {
            string name = asset.FullName ?? string.Empty;
            foreach (AssetCreator creator in context.Creators)
            {
                if (creator.TypeName == name)
                {
                    return creator;
                }
            }
        }

        return null;
    }

    /// Writes a settings block's `values`, the profile asset's values layout, into the profile
    /// asset `instance`, its other fields kept.
    [RequiresUnreferencedCode("Reads and writes a profile asset's fields by reflection.")]
    public static Result WriteValues(Instance instance, object? values)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if ((instance.ReadObject() is not SettingsProfileAsset asset) || (values == null))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        asset.SetValues(values);
        return instance.WriteObject(asset);
    }

    /// An edit made live in `profile`, the values `system` has in effect: the asset's write is
    /// queued for the save of the page whose history is `owner` (EditorContext.RegisterAssetEdit),
    /// the values taken now since the drain may come later.
    [RequiresUnreferencedCode("Reads and writes a profile asset's fields by reflection.")]
    public static void QueueEdit(EditorContext context, EditorCommandStack owner,
        SceneSystem system, Guid profile)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(system);

        Project.EditorProject? project = context.Project;
        if ((project == null) || (profile == Guid.Empty) || (system.SettingsProfile != profile))
        {
            return;
        }

        Instance? instance = project.SourceDb.GetInstance(profile);
        if (instance?.ReadObject() is not SettingsProfileAsset asset)
        {
            return;
        }

        asset.SetValues(system.EffectiveSettings!);
        context.RegisterAssetEdit(owner, profile, db =>
        {
            Instance? target = db.GetInstance(profile);
            return (target != null) ? target.WriteObject(asset) : Result.Fail(ErrorCode.NotFound);
        });
    }

    /// Make Profile: a new profile asset named `name`, in the creator's default group, holding the
    /// block's values in effect, and the block switched to it as one undo step. The new instance, or
    /// null with a notice.
    [RequiresUnreferencedCode("Reads and writes a profile asset's fields by reflection.")]
    public static Instance? Make(EditorContext context, SceneEditContext edit, Type settingsType,
        string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(edit);

        Project.EditorProject? project = context.Project;
        SceneSystem? system = edit.FindSystemBySettingsType(settingsType);
        if ((project == null) || (system == null))
        {
            return null;
        }

        if (context.IsCookBusy)
        {
            context.Notify(NoticeKind.Info,
                "Make Profile: a cook is running; try again when it finishes.");
            return null;
        }

        AssetCreator? creator = CreatorFor(context, system);
        if (creator == null)
        {
            context.Notify(NoticeKind.Error, "Make Profile: nothing creates this profile.");
            return null;
        }

        Instance? instance = creator.Create(null, project.SourceDb.RootGroup,
            project.SourcesRoot(), name, project.CodeRoot());
        if ((instance == null) || WriteValues(instance, system.EffectiveSettings).IsError)
        {
            context.Notify(NoticeKind.Error, "Make Profile: the profile could not be written.");
            return instance;
        }

        Guid id = instance.Id;
        _ = edit.MutateSceneSettings(settingsType, s => s.UseSettingsProfile(id));

        // The profile's product, so the block's reference binds.
        context.RequestCook();
        return instance;
    }
}
