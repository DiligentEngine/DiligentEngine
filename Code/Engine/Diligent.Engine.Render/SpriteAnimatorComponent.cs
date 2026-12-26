using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// Where a sprite animator is in its clip.
public enum SpriteAnimatorState : byte
{
    /// Nothing playing: never started, or stopped.
    Idle,

    Playing,

    /// A clip played once reached its end and holds its last frame.
    Ended,
}

/// Plays a clip of its sprite's atlas: each frame the clip shows becomes the sprite's frame, the
/// clip's events go to the entity as they pass, and a clip played once tells the entity it ended.
[SerializableComponent("spriteAnimator")]
[Reflect]
[DisplayName("Sprite Animator")]
[Category("Rendering")]
[Description("Plays a clip of the sprite's atlas, raising the clip's events and its end.")]
public struct SpriteAnimatorComponent : ISerializable
{
    /// The atlas clip played when the scene starts, and by Play without a name.
    public string Clip = string.Empty;

    /// How fast the clip runs: one as authored, two twice as fast.
    public float Speed = 1.0f;

    [DisplayName("Play on Start")]
    public bool PlayOnStart = true;

    /// The clip playing now, which Play may have changed. Runtime only.
    [Hidden]
    public string Playing = string.Empty;

    /// Seconds into the playing clip. Runtime only.
    [Hidden]
    public float Time;

    [Hidden]
    public SpriteAnimatorState State;

    /// Whether the start's play has been made. Runtime only.
    [Hidden]
    public bool Started;

    public SpriteAnimatorComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "clip", ref Clip);
        SerializeValue(ar, "speed", ref Speed);
        SerializeValue(ar, "playOnStart", ref PlayOnStart);
    }
}
