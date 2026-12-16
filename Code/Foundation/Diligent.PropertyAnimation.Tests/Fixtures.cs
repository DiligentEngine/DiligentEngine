using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.PropertyAnimation.Tests;

/// A nested value on the test component, which is what the "Light.Tint" path walks into.
///
/// A STRUCT, deliberately: a nested value member is the case the write has to store back up the
/// chain, because setting a field on its box mutates the box alone.
public struct AnimLight
{
    public Color Tint;

    public AnimLight() => Tint = new Color(0.0f, 0.0f, 0.0f, 1.0f);
}

/// A component shaped object with animatable leaf and nested properties.
///
/// [Reflect], as the Beef had it: a path resolves through the field accessors generated for a
/// component, a [Reflect] type and the structs they hold, and this is no managed component.
[Reflect]
public sealed class AnimComponent
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);
    public Quaternion Rotation = Quaternion.Identity;
    public float Intensity;
    public AnimLight Light = new AnimLight();
}

/// The project's reflect catalog, which [Reflect] asks for.
[ReflectCatalog]
public static partial class PropertyAnimationTestReflection
{
}
