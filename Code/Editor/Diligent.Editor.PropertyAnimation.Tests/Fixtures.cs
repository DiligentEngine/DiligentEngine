using Diligent.Core;

namespace Diligent.Editor.PropertyAnimation.Tests;

/// A nested struct, the Light.Tint path.
public struct TestLight
{
    public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public TestLight()
    {
    }
}

/// A component-like struct: animatable leaves (Float3, Quat, float), a nested Color, and a
/// non-animatable int the collector must skip.
public struct TestComp
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);
    public Quaternion Rotation = Quaternion.Identity;
    public float Intensity;
    public int Flags;
    public TestLight Light = new TestLight();

    public TestComp()
    {
    }
}

/// A plain value component: its fields are visible through the manager's component type, so the
/// binding resolver finds them.
public struct PreviewComp
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);

    public PreviewComp()
    {
    }
}
