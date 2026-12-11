namespace Diligent.Engine.Animation;

/// The entity events an animation posts to its scene (Scene.PostEntityEvent), which an entity's
/// listeners hear by name: a one-shot that ended (the animation facade's PlayOneShot), with its
/// clip's id, and a clip event the animation passed, with the event's name.
public static class AnimationEntityEvents
{
    public const string Finished = "animationFinished";

    public const string ClipEvent = "animationEvent";
}
