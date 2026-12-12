using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene.Tests;

/// A system with a settings block, for the scene setting commands.
///
/// THE BEEF'S BLOCK WAS A STRUCT the system handed out by address; the port's SceneSystem answers
/// the block as an OBJECT, so a fixture's block is a class.
public sealed class WindSystem : SceneSystem
{
    public WindSettings Block { get; } = new WindSettings();

    public override System.Type SettingsType => typeof(WindSettings);

    public override object Settings => Block;

    public override string SettingsId => "wind";

    public override void SerializeSettings(ISerializer ar) =>
        SerializeValue(ar, "speed", ref Block.Speed);
}
