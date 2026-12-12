using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene.Tests;

/// A NON serializable component with reflected fields, so a remove undo goes through the per field
/// snapshot and a property edit through reflection.
[Component]
public struct Widget
{
    public float Speed = 1.0f;
    public bool Spin;
    public Float3 Offset = new Float3(0, 0, 0);
    public TestMode Mode = TestMode.Off;

    public Widget()
    {
    }
}
