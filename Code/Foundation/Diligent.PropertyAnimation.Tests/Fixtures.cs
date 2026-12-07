using Diligent.Core;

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
/// The Beef needed [Reflect(.All)] on both of these, its reflection being opt-in. .NET reflects
/// what is loaded, so there is nothing to opt into.
public sealed class AnimComponent
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);
    public Quaternion Rotation = Quaternion.Identity;
    public float Intensity;
    public AnimLight Light = new AnimLight();
}
