using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.PropertyAnimation;

/// What a source does around a player's writes to one target, made before its first write. The
/// player keeps it for the play and calls Restored once it has put back the values it changed (a
/// restoring finish). Dropping it without Restored leaves things as the writes left them.
public abstract class PropertyTargetWrites
{
    public abstract void Restored();
}

/// A target a source offers on a scene, for the editors: its name (a track's Target) and either
/// the type whose animatable fields its tracks can key, or the properties its source lists itself.
public sealed class PropertyTargetInfo
{
    public string Name { get; set; } = string.Empty;

    public Type? Type { get; set; }

    /// The properties a track can key, as the source lists them, for a target with no type to
    /// walk (a material's properties, named by its shader). Null when Type says.
    public List<AnimatablePropertyInfo>? Properties { get; set; }
}

/// Finds the targets of the tracks that name it. Property animation registers `component` and
/// `settings`; a domain or a plugin registers its own (PropertyTargetSources.Register) for what it
/// owns, and takes it back when it unloads.
public abstract class PropertyTargetSource
{
    /// The stable name a track saves as its Source.
    public abstract string Id { get; }

    /// Whether a track of it is played on an entity (a sequence binds it to one of the cast).
    public abstract bool NeedsEntity { get; }

    /// Finds target on scene: sets outTarget.Owner (what the source keeps to find the instance
    /// again, null when it needs nothing) and outTarget.Type (what the path walks). False when the
    /// scene has no such target.
    public abstract bool Resolve(Scene scene, string target, TrackTarget outTarget);

    /// Binds propertyPath on a resolved target into target.Binding: by default a walk of
    /// target.Type's fields. A source whose properties are not fields (a material's, named by its
    /// shader) binds a key instead. Leaves the binding unresolved for a path it does not know.
    public virtual void Bind(TrackTarget target, string propertyPath)
    {
        ArgumentNullException.ThrowIfNull(target);
        PropertyBindingResolver.Resolve(target.Type, propertyPath, target.Binding);
    }

    /// The target's value through its binding; empty when there is none to read (the entity lacks
    /// the component).
    public abstract PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity);

    /// The value as the scene shows it, where that is not what Read gives (a settings block on a
    /// shared profile shows the profile's): what an editor keys a new track with. Read by default.
    public virtual PropertyValue ReadShown(Scene scene, TrackTarget target, EntityHandle entity) =>
        Read(scene, target, entity);

    /// Writes value to the target; false when nothing was written.
    public abstract bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value);

    /// What happens around a player's writes to target (see PropertyTargetWrites), which the
    /// caller owns; none by default.
    public virtual PropertyTargetWrites? BeginWrites(Scene scene, TrackTarget target) => null;

    /// The targets it offers on scene (for entity, when it needs one), for the editors. The caller
    /// owns what it adds.
    public abstract void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets);
}

/// The registered target sources: the two built in (never unregistered) and those domains and
/// plugins add. Registration runs as hosts and plugins load, on any thread.
///
/// The Beef TOOK OWNERSHIP of a registered source and deleted it on replacement or withdrawal,
/// including a source refused for using a built in id. Nothing is deleted here: a withdrawn source
/// is simply dropped, and a refused one is handed back by doing nothing with it.
public static class PropertyTargetSources
{
    /// An entity's component, or its transform: what every track was before targets had sources.
    public const string Component = "component";

    /// A scene system's settings block, by its settings id (`environment`).
    public const string Settings = "settings";

    private static readonly ComponentTargetSource ComponentSource = new ComponentTargetSource();
    private static readonly SettingsTargetSource SettingsSource = new SettingsTargetSource();
    private static readonly Lock AddedLock = new Lock();
    private static readonly List<PropertyTargetSource> Added = [];

    /// Registers source, replacing one of the same id. A domain or a plugin calls it as it loads;
    /// one under a built in id is refused.
    public static void Register(PropertyTargetSource? source)
    {
        if ((source == null) || IsBuiltIn(source.Id))
        {
            return;
        }

        lock (AddedLock)
        {
            for (int i = 0; i < Added.Count; i++)
            {
                if (string.Equals(Added[i].Id, source.Id, StringComparison.Ordinal))
                {
                    Added[i] = source;
                    return;
                }
            }

            Added.Add(source);
        }
    }

    /// Takes back the source of id (as its domain or plugin unloads). The two built in stay.
    public static void Unregister(string id)
    {
        lock (AddedLock)
        {
            for (int i = 0; i < Added.Count; i++)
            {
                if (string.Equals(Added[i].Id, id, StringComparison.Ordinal))
                {
                    Added.RemoveAt(i);
                    return;
                }
            }
        }
    }

    /// The source registered under id, or null.
    public static PropertyTargetSource? Find(string id)
    {
        if (string.Equals(id, Component, StringComparison.Ordinal))
        {
            return ComponentSource;
        }

        if (string.Equals(id, Settings, StringComparison.Ordinal))
        {
            return SettingsSource;
        }

        lock (AddedLock)
        {
            foreach (PropertyTargetSource held in Added)
            {
                if (string.Equals(held.Id, id, StringComparison.Ordinal))
                {
                    return held;
                }
            }
        }

        return null;
    }

    /// Every registered source, the two built in first.
    public static void All(List<PropertyTargetSource> outSources)
    {
        ArgumentNullException.ThrowIfNull(outSources);

        outSources.Add(ComponentSource);
        outSources.Add(SettingsSource);
        lock (AddedLock)
        {
            outSources.AddRange(Added);
        }
    }

    private static bool IsBuiltIn(string id) =>
        string.Equals(id, Component, StringComparison.Ordinal)
        || string.Equals(id, Settings, StringComparison.Ordinal);
}

/// An entity's component, by its type's reflected name, or the entity's own transform
/// (TrackTargets.Transform), which is read and written through the scene so its world matrix
/// follows.
///
/// A COMPONENT IS READ AND WRITTEN AS A BOX, where the Beef took its address out of the pool. So
/// the component path is now the same read, change, write back the Beef already used for the
/// transform: there is one shape here rather than two.
public sealed class ComponentTargetSource : PropertyTargetSource
{
    public override string Id => PropertyTargetSources.Component;

    public override bool NeedsEntity => true;

    public override bool Resolve(Scene scene, string target, TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTarget);

        if (string.Equals(target, TrackTargets.Transform, StringComparison.Ordinal))
        {
            outTarget.Owner = null;
            outTarget.Type = typeof(Transform);
            return true;
        }

        ComponentManagerBase? manager = scene.FindManagerByComponentName(target);
        if (manager?.ComponentType == null)
        {
            return false;
        }

        outTarget.Owner = manager;
        outTarget.Type = manager.ComponentType;
        return true;
    }

    public override PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(target);

        if (target.Owner == null)
        {
            return PropertyBindingResolver.Read(target.Binding, scene.GetLocalTransform(entity));
        }

        ComponentManagerBase manager = (ComponentManagerBase)target.Owner;
        object? component = manager.GetComponentBoxed(entity);
        return (component == null)
            ? PropertyValue.Empty
            : PropertyBindingResolver.Read(target.Binding, component);
    }

    public override bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(target);

        if (target.Owner == null)
        {
            // Read, change, write back: SetLocalTransform marks the world matrix dirty, which a
            // write into the field would not.
            object local = scene.GetLocalTransform(entity);
            if (!PropertyBindingResolver.Write(target.Binding, local, value).IsOk)
            {
                return false;
            }

            scene.SetLocalTransform(entity, (Transform)local);
            return true;
        }

        ComponentManagerBase manager = (ComponentManagerBase)target.Owner;
        object? component = manager.GetComponentBoxed(entity);
        if (component == null)
        {
            return false;
        }

        if (!PropertyBindingResolver.Write(target.Binding, component, value).IsOk)
        {
            return false;
        }

        // The box is a COPY, so storing it back is what makes the write land, and it is what marks
        // the component as written.
        return manager.SetComponentBoxed(entity, component);
    }

    public override void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTargets);

        outTargets.Add(new PropertyTargetInfo
        {
            Name = TrackTargets.Transform,
            Type = typeof(Transform),
        });

        scene.ForEachManager(manager =>
        {
            if ((manager.ComponentType == null) || !manager.HasComponent(entity))
            {
                return;
            }

            outTargets.Add(new PropertyTargetInfo
            {
                Name = manager.ComponentType.Name,
                Type = manager.ComponentType,
            });
        });
    }
}

/// A scene system's settings block, by its settings id. Writes go to the scene's own block, never
/// a shared profile; a system on a profile is given the profile's values as its own before the
/// first write (BeginWrites), and the profile back when the player restores.
public sealed class SettingsTargetSource : PropertyTargetSource
{
    public override string Id => PropertyTargetSources.Settings;

    public override bool NeedsEntity => false;

    public override bool Resolve(Scene scene, string target, TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTarget);

        SceneSystem? system = scene.FindSystemBySettingsId(target);
        if (system?.SettingsType == null)
        {
            return false;
        }

        outTarget.Owner = system;
        outTarget.Type = system.SettingsType;
        return true;
    }

    public override PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(target);

        SceneSystem system = (SceneSystem)target.Owner!;
        return PropertyBindingResolver.Read(target.Binding, system.Settings);
    }

    /// The values in effect: the profile's while the system is on one.
    public override PropertyValue ReadShown(Scene scene, TrackTarget target, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(target);

        SceneSystem system = (SceneSystem)target.Owner!;
        return PropertyBindingResolver.Read(target.Binding, system.EffectiveSettings);
    }

    public override bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(target);

        SceneSystem system = (SceneSystem)target.Owner!;

        // A settings block is a reference, so the write lands in place: there is no box to store
        // back, which is the one way this differs from a component.
        return PropertyBindingResolver.Write(target.Binding, system.Settings, value).IsOk;
    }

    public override PropertyTargetWrites? BeginWrites(Scene scene, TrackTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        SceneSystem system = (SceneSystem)target.Owner!;
        Guid profile = system.SettingsProfile;
        if (profile == Guid.Empty)
        {
            // The scene's own values already: nothing to give back.
            return null;
        }

        system.CopySettingsProfileIntoScene();
        return new ProfileGivenBack(system, profile);
    }

    public override void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTargets);

        foreach (SceneSystem system in scene.Systems)
        {
            if ((system.SettingsType == null) || string.IsNullOrEmpty(system.SettingsId))
            {
                continue;
            }

            outTargets.Add(new PropertyTargetInfo
            {
                Name = system.SettingsId,
                Type = system.SettingsType,
            });
        }
    }

    /// The profile a system was on before a player's first write, put back once it restores.
    private sealed class ProfileGivenBack : PropertyTargetWrites
    {
        private readonly SceneSystem m_system;
        private readonly Guid m_profile;

        public ProfileGivenBack(SceneSystem system, Guid profile)
        {
            m_system = system;
            m_profile = profile;
        }

        public override void Restored() => m_system.UseSettingsProfile(m_profile);
    }
}
