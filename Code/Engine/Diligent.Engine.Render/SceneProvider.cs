using Diligent.Render;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// A render data provider bound to ONE scene.
///
/// The provider interface itself is scene free, which is what keeps the renderer free of Scenes;
/// this pairing is where the binding lives instead. Both halves are BORROWED, and the pairing is
/// dropped when the scene goes.
public readonly struct SceneProvider
{
    public SceneProvider(Scene scene, IRenderDataProvider provider)
    {
        Scene = scene;
        Provider = provider;
    }

    public Scene Scene { get; }

    public IRenderDataProvider Provider { get; }
}
