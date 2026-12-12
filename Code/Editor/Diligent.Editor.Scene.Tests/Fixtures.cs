using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene.Tests;

public enum TestMode : uint
{
    Off = 0,
    Slow = 1,
    Fast = 2,
}

/// A serializable component, so a destroy or remove undo restores it from its bytes.
[SerializableComponent("test.health")]
public struct Health : ISerializable
{
    public int Amount;

    public void Serialize(ISerializer ar) => SerializeValue(ar, "amount", ref Amount);
}

public sealed class HealthManager : SerializableComponentManager<Health>
{
}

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

public sealed class WidgetManager : ComponentManager<Widget>
{
}

public sealed class WindSettings
{
    public float Speed = 1.0f;
}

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
