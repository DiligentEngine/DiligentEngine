using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Input.Resource.Tests;

/// The cooked wrapper around a map: the envelope the resource adds, and the registration
/// without which an instance reads its primary back as null.
public class InputMapResourceTests
{
    [Fact]
    public void ACookedMapRoundTripsThroughTheResourceEnvelope()
    {
        InputMapResource authored = Authored();

        // Through the interface: [Serialized] emits the body as an EXPLICIT implementation, so
        // the interface is where the method is.
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        ((ISerializable)authored).Serialize(writer);
        Assert.True(writer.IsOk);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        InputMapResource loaded = new InputMapResource();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ((ISerializable)loaded).Serialize(reader);
        Assert.True(reader.IsOk);

        ActionSet set = Assert.Single(loaded.Map.Sets);
        Assert.Equal("Gameplay", set.Name);
        Assert.Equal(3, set.Priority);

        InputAction action = Assert.Single(set.Actions);
        Assert.Equal("Jump", action.Name);
        Assert.Equal(ActionKind.Button, action.Kind);
        Assert.Equal(InteractionKind.Hold, action.Interaction.Kind);
        Assert.Equal(0.4f, action.Interaction.Seconds);
        Assert.Equal(5.0f, action.Processors.Sensitivity);
        Assert.Equal(2.0f, action.Processors.ResponseExponent);

        Assert.Equal(2, action.Bindings.Count);
        Assert.Equal(BindingSource.Key, action.Bindings[0].Source);
        Assert.Equal(44u, action.Bindings[0].Code);
        Assert.Equal(4u, action.Bindings[0].Modifiers);
        Assert.Equal(BindingSource.GamepadStick, action.Bindings[1].Source);
        Assert.Equal(0.25f, action.Bindings[1].DeadZone);
        Assert.True(action.Bindings[1].Invert);
    }

    /// The registration is what makes a stored primary decodable. Without it an instance
    /// writes fine and reads back null, which looks like a missing asset rather than a
    /// missing call.
    [Fact]
    public void TheResourceTypeRegisters()
    {
        SerializableRegistry registry = new SerializableRegistry();
        InputResources.RegisterAll(registry);

        Assert.True(registry.IsRegistered(InputMapResource.StableTypeId));
        Assert.True(registry.IsRegistered(TypeId.Of("Diligent.Input.Resource.InputMapResource")),
            "registered under the name an instance stores");

        Assert.IsType<InputMapResource>(registry.Create(InputMapResource.StableTypeId));
    }

    private static InputMapResource Authored()
    {
        InputMapResource resource = new InputMapResource();

        ActionSet gameplay = new ActionSet
        {
            Name = "Gameplay",
            Priority = 3,
        };
        resource.Map.Sets.Add(gameplay);

        // A struct property gives back a COPY, so the whole value is assigned rather than one
        // of its fields written through the getter, which would change nothing.
        InputAction jump = new InputAction
        {
            Name = "Jump",
            Kind = ActionKind.Button,
            Interaction = new Interaction
            {
                Kind = InteractionKind.Hold,
                Seconds = 0.4f,
            },
        };

        Binding key = new Binding
        {
            Source = BindingSource.Key,
            Code = 44,
            Modifiers = 4,
        };
        jump.Bindings.Add(key);

        Binding stick = new Binding
        {
            Source = BindingSource.GamepadStick,
            DeadZone = 0.25f,
            Invert = true,
        };
        jump.Bindings.Add(stick);

        ActionProcessors processors = jump.Processors;
        processors.Sensitivity = 5.0f;
        processors.ResponseExponent = 2.0f;
        jump.Processors = processors;
        gameplay.Actions.Add(jump);

        return resource;
    }
}
