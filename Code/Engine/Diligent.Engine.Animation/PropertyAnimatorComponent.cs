using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// Plays ONE property animation clip on its entity, whose tracks drive reflected properties on
/// that entity's own components.
///
/// The serialized shape is the clip reference and the playback tunables. The clock, the
/// bindings and the bound clip are runtime state the manager owns.
///
/// PHYSICS: the animator writes the transform like any other property, and on an entity with a
/// DYNAMIC body physics is authoritative, its own pose sync running in a different phase and
/// overwriting this. Animate the transform of a KINEMATIC or non physical entity; a dynamic
/// body's other properties animate perfectly well.
[SerializableComponent("property_animator")]
[Reflect]
[DisplayName("Property Animator")]
[Category("Animation")]
[Description("Plays a property animation clip on the entity, animating its transform and component values.")]
public struct PropertyAnimatorComponent : ISerializable, IComponentResources
{
    [DisplayName("Clip")]
    public Ref<PropertyAnimationClip> Clip = new Ref<PropertyAnimationClip>(Guid.Empty);

    [DisplayName("Autoplay")]
    public bool AutoPlay = true;

    [DisplayName("Speed")]
    public float Speed = 1.0f;

    [DisplayName("Loop Mode")]
    public PropertyLoopMode LoopMode = PropertyLoopMode.Loop;

    // ---- runtime state ----

    [Hidden]
    public bool Playing = false;

    [Hidden]
    public float Time = 0.0f;

    [Hidden]
    public sbyte PingPongDirection = 1;

    /// The clip the bindings were built for, BORROWED and compared by reference.
    [Hidden]
    public PropertyAnimationClip? BoundClip = null;

    /// MADE AND CLEARED BY THE MANAGER, like every other list a component points at.
    [Hidden]
    public List<TrackTarget>? Bindings = null;

    /// Per binding: its source told of the writes (BeginWrites). The manager's too.
    [Hidden]
    public List<bool>? Written = null;

    public PropertyAnimatorComponent()
    {
    }

    /// Playback, which mutates only the clock and the state: the manager's tick applies it.
    public void Play()
    {
        Playing = true;
        Time = 0.0f;
        PingPongDirection = 1;
    }

    public void Stop()
    {
        Playing = false;
        Time = 0.0f;
    }

    public void Pause() => Playing = false;

    public void Resume() => Playing = true;

    public void ResolveResources(ResourceManager manager) => Clip.Bind(manager);

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "clip", ref Clip.Id);
        SerializeValue(ar, "autoplay", ref AutoPlay);
        SerializeValue(ar, "speed", ref Speed);

        byte mode = (byte)LoopMode;
        SerializeValue(ar, "loopMode", ref mode);
        LoopMode = (PropertyLoopMode)mode;
    }
}
