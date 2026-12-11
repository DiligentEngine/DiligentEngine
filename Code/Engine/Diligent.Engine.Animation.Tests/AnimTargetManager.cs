using Diligent.Scenes;

namespace Diligent.Engine.Animation.Tests;

/// The pool of animation targets. Named so a track's component type resolves to it.
public sealed class AnimTargetManager : SerializableComponentManager<AnimTarget>
{
}
