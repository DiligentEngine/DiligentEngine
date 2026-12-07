using System;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// A plain system carrying settings rather than components, which is the other half of
/// what a scene stream has to persist.
///
/// The Beef held the block in a public `Settings` field and overrode `SettingsInstance` to hand
/// out its address. The base's object valued member is itself called `Settings`, and one type
/// cannot hold a field and an override of that name, so the typed block is `Block` and the
/// override answers with it.
public class WorldSystem : SceneSystem
{
    public WorldSettings Block { get; } = new WorldSettings();

    public override Type SettingsType => typeof(WorldSettings);

    public override object? Settings => Block;

    public override string SettingsId => "test.World";

    public override void SerializeSettings(ISerializer ar)
    {
        SerializeValue(ar, "gravity", ref Block.Gravity);
        SerializeValue(ar, "wind", ref Block.Wind);
    }
}
