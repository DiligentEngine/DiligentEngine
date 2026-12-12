using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene.Tests;

/// Measures every entity as one box far from the origin, as a render or physics domain answers:
/// content a view must look away from the origin to show.
public sealed class FarBox : SceneSystem, ISceneEntityBounds
{
    public static AABB Box => new AABB(new Float3(190.0f, 0.0f, -310.0f),
        new Float3(210.0f, 10.0f, -290.0f));

    public override ISceneEntityBounds AsEntityBounds => this;

    public bool EntityBounds(Diligent.Scenes.Scene scene, EntityHandle entity, out AABB outBounds)
    {
        outBounds = Box;
        return true;
    }
}
