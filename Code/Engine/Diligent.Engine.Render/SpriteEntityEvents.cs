namespace Diligent.Engine.Render;

/// The entity events a sprite animator posts to its scene (Scene.PostEntityEvent), which an
/// entity's listeners hear by name: a clip event it passed, with the event's name and the clip's,
/// and a clip played once that ended, with the clip's name.
public static class SpriteEntityEvents
{
    public const string ClipEvent = "spriteEvent";

    public const string Finished = "spriteFinished";
}
