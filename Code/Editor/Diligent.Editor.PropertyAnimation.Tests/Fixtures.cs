using Diligent.Core;
using Diligent.Core.Reflection;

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
/// non-animatable int the collector must skip. [Reflect], since it is no managed component: a
/// path resolves through the field accessors generated for components and [Reflect] types.
[Reflect]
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

/// The project's reflect catalog, which [Reflect] asks for.
[ReflectCatalog]
public static partial class EditorPropertyAnimationTestReflection
{
}
