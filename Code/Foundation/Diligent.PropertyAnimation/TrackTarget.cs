using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.PropertyAnimation;

/// Why a track target is not resolved.
public enum TrackTargetStatus
{
    Resolved,

    /// No target source of the track's source id is registered (a plugin's, not loaded).
    UnknownSource,

    /// The source finds nothing of that name on the scene.
    UnknownTarget,

    /// The path names no property of it.
    UnknownProperty,

    /// The property's type is not the one the track's kind writes.
    KindMismatch,
}

/// A track's target bound on one scene by its source: what the source found (stable for the
/// scene's life: a component's manager, a scene system; null for the transform), the type its path
/// walks and the property chain. A component itself is found again on every read and write, never
/// kept, since its pool moves components.
///
/// The Beef kept what the source found as a `void*` it cast back. It was always a real object, so
/// here it simply is one.
public sealed class TrackTarget
{
    /// BORROWED: the registered source that resolved it.
    public PropertyTargetSource? Source { get; set; }

    /// BORROWED, the source's to read.
    public object? Owner { get; set; }

    public Type? Type { get; set; }

    public PropertyBinding Binding { get; } = new PropertyBinding();

    public TrackTargetStatus Status { get; set; } = TrackTargetStatus.UnknownProperty;

    public bool IsResolved => Status == TrackTargetStatus.Resolved;
}

/// A track's target on a scene: bound once (Resolve), then read and written on any entity there.
/// What every player of tracks needs (the animator, the sequencer, the editor's preview), so none
/// of them keeps its own copy.
public static class TrackTargets
{
    /// The component type under which a track animates the entity's own transform (position,
    /// rotation, scale). The transform belongs to the scene, not to a component, so it is read and
    /// written through Get/SetLocalTransform, which keeps the world matrix in step. Reserved: a
    /// real component may not take this name.
    public const string Transform = "Transform";

    /// The reflected type a track of kind writes.
    public static Type LeafTypeOf(TrackValueKind kind) =>
        kind switch
        {
            TrackValueKind.Float => typeof(float),
            TrackValueKind.Float3 => typeof(Float3),
            TrackValueKind.Color => typeof(Color),
            _ => typeof(Quaternion),
        };

    /// Binds target and propertyPath through the source source (`component` when empty) on scene
    /// into outTarget. Not resolved when the source, the target or the path is unknown.
    [RequiresUnreferencedCode("Resolves a property path by reflection; see open question 6.")]
    public static void Resolve(Scene scene, string source, string target, string propertyPath,
        TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(outTarget);

        outTarget.Binding.Clear();
        outTarget.Owner = null;
        outTarget.Type = null;
        outTarget.Source = PropertyTargetSources.Find(
            string.IsNullOrEmpty(source) ? PropertyTargetSources.Component : source);
        if (outTarget.Source == null)
        {
            outTarget.Status = TrackTargetStatus.UnknownSource;
            return;
        }

        if (!outTarget.Source.Resolve(scene, target, outTarget) || (outTarget.Type == null))
        {
            outTarget.Owner = null;
            outTarget.Type = null;
            outTarget.Status = TrackTargetStatus.UnknownTarget;
            return;
        }

        PropertyBindingResolver.Resolve(outTarget.Type, propertyPath, outTarget.Binding);
        outTarget.Status = outTarget.Binding.IsResolved
            ? TrackTargetStatus.Resolved
            : TrackTargetStatus.UnknownProperty;
    }

    /// Binds track's target on scene, and checks that its property's type is the one its kind
    /// writes (KindMismatch otherwise, since every write would fail).
    [RequiresUnreferencedCode("Resolves a property path by reflection; see open question 6.")]
    public static void Resolve(Scene scene, PropertyTrack track, TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(outTarget);

        Resolve(scene, track.Source, track.Target, track.PropertyPath, outTarget);
        if (!outTarget.IsResolved)
        {
            return;
        }

        if (outTarget.Binding.Chain[^1].FieldType != LeafTypeOf(track.Kind))
        {
            outTarget.Status = TrackTargetStatus.KindMismatch;
        }
    }

    /// The target's value (on entity, for a source that needs one); empty when it is not resolved,
    /// or there is nothing to read (the entity has no such component).
    [RequiresUnreferencedCode("Reads a field by reflection; see open question 6.")]
    public static PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(target);

        if ((target.Source == null) || !target.Binding.IsResolved)
        {
            return PropertyValue.Empty;
        }

        return target.Source.Read(scene, target, entity);
    }

    /// Writes value to the target; false when nothing was written. The transform goes through
    /// SetLocalTransform, so its world matrix follows.
    [RequiresUnreferencedCode("Writes a field by reflection; see open question 6.")]
    public static bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(target);

        if ((target.Source == null) || !target.Binding.IsResolved)
        {
            return false;
        }

        return target.Source.Write(scene, target, entity, value);
    }

    /// Samples track at time over the target's live value (channels without keys keep it) and
    /// writes it: one track's step for a player. False when nothing was written.
    [RequiresUnreferencedCode("Reads and writes fields by reflection; see open question 6.")]
    public static bool Apply(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyTrack track, float time)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(track);

        if (!target.IsResolved)
        {
            return false;
        }

        PropertyValue current = Read(scene, target, entity);
        return Write(scene, target, entity, track.SampleMerged(time, current));
    }
}
