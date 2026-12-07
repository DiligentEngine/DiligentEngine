using Diligent.Core;

namespace Diligent.Scenes.Resource.Tests;

/// One per scene settings block.
///
/// A CLASS, where the Beef had a struct the system handed out by address: SceneSystem.Settings is
/// an object rather than a `void*`, so a block an inspector writes through has to be one. FIELDS
/// rather than properties, because SerializeSettings takes each one by `ref` and a property has
/// no reference to give.
public sealed class WorldSettings
{
    public float Gravity = -9.81f;
    public Float3 Wind = Float3.Zero;
}
