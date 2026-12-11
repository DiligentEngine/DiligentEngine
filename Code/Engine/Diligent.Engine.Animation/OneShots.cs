using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Animation;

/// A one-shot a caller asked for (the Animation facade's PlayOneShot), on either kind of
/// animated entity: the manager starts it over the entity's pose once its clip has loaded, and
/// reports its end. Runtime only.
public struct OneShotRuntime
{
    /// Asked for, then playing.
    public Ref<AnimationClip> Clip = new Ref<AnimationClip>(Guid.Empty);

    public OneShotSettings Settings = new OneShotSettings();

    /// Asked for, its clip not yet started.
    public bool Pending = false;

    /// Started over the pose, not yet reported ended.
    public bool Playing = false;

    /// Its clip's id (nil for a clip made in code).
    public Guid PlayingId = Guid.Empty;

    /// Keeps the clip the overlay plays loaded, from its start until another one-shot starts or
    /// the animator goes: the overlay samples it while it blends out, whatever Clip names by
    /// then.
    public ResourceHold? PlayingHold = null;

    public OneShotRuntime()
    {
    }
}

/// A clip event a player passed: its entity and the event's name, for the animation subsystem's
/// listeners.
public sealed class ClipEventFired
{
    public ClipEventFired(EntityHandle entity, string name)
    {
        Entity = entity;
        Name = name;
    }

    public EntityHandle Entity { get; }

    /// A string, where the Beef owned an appended String it deleted with the record.
    public string Name { get; }
}

/// A one-shot that ended: its entity and its clip, for the animation subsystem's listeners.
public readonly struct OneShotEnded
{
    public OneShotEnded(EntityHandle entity, Guid clip)
    {
        Entity = entity;
        Clip = clip;
    }

    public EntityHandle Entity { get; }

    public Guid Clip { get; }
}

/// What the two animation managers do with a one-shot each tick.
public static class OneShots
{
    /// Starts a requested one-shot over `overlay` once its clip has loaded.
    public static void Start(ref OneShotRuntime oneShot, PoseOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);

        if (!oneShot.Pending)
        {
            return;
        }

        AnimationClip? clip = oneShot.Clip.Get;
        if (clip == null)
        {
            // Still loading.
            return;
        }

        overlay.PlayOneShot(clip, oneShot.Settings);
        ResourceHold.Replace(ref oneShot.PlayingHold, oneShot.Clip.Handle);
        oneShot.Playing = true;
        oneShot.PlayingId = oneShot.Clip.Id;
        oneShot.Pending = false;
    }

    /// After the player's tick: a one-shot that ended joins `ended` (a new one asked for since
    /// has not started yet, so the end is the old one's).
    public static void Ended(ref OneShotRuntime oneShot, bool endedNow, EntityHandle owner,
        List<OneShotEnded> ended)
    {
        ArgumentNullException.ThrowIfNull(ended);

        if (!endedNow || !oneShot.Playing)
        {
            return;
        }

        ended.Add(new OneShotEnded(owner, oneShot.PlayingId));
        oneShot.Playing = false;
    }

    /// Asks for `clip` (by asset id, bound through `resources`) to play over the entity's
    /// animation. Nothing without a clip or a manager to bind it through.
    public static void Request(ref OneShotRuntime oneShot, ResourceManager? resources, Guid clip,
        OneShotSettings settings)
    {
        if ((clip == Guid.Empty) || (resources == null))
        {
            return;
        }

        oneShot.Clip.SetId(clip);
        oneShot.Clip.Rebind(resources);
        OneShotSettings clamped = settings;
        clamped.BlendIn = Max(0.0f, settings.BlendIn);
        clamped.BlendOut = Max(0.0f, settings.BlendOut);
        oneShot.Settings = clamped;
        oneShot.Pending = true;
    }

    /// Blends the entity's one-shot out over `blendOut` seconds; one only asked for is dropped.
    public static void Stop(ref OneShotRuntime oneShot, PoseOverlay? overlay, float blendOut)
    {
        oneShot.Pending = false;
        overlay?.StopOneShot(Max(0.0f, blendOut));
    }

    /// From the request until the one-shot has blended out.
    public static bool IsPlaying(in OneShotRuntime oneShot, PoseOverlay? overlay) =>
        oneShot.Pending || ((overlay != null) && overlay.IsPlayingOneShot);
}
