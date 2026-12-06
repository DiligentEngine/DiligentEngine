using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Input.Tests;

/// The binding data model: what it stores, and that it survives a round trip.
public class InputMapTests
{
    /// A map with one set, one action of each kind, and bindings that exercise the fields
    /// different sources actually read.
    private static void Populate(InputMap map)
    {
        ActionSet set = new ActionSet();
        set.Name = "Gameplay";
        set.Priority = 10;

        InputAction jump = new InputAction();
        jump.Name = "Jump";
        jump.Kind = ActionKind.Button;
        jump.Interaction = new Interaction { Kind = InteractionKind.Hold, Seconds = 0.5f };
        jump.Bindings.Add(new Binding { Source = BindingSource.Key, Code = 44, Modifiers = 2 });
        set.Actions.Add(jump);

        InputAction move = new InputAction();
        move.Name = "Move";
        move.Kind = ActionKind.Axis2D;
        move.Processors = new ActionProcessors
        {
            Sensitivity = 3.0f, Gravity = 6.0f, Snap = true, ResponseExponent = 2.0f,
            TimeScale = true,
        };
        move.Bindings.Add(new Binding
        {
            Source = BindingSource.Composite2D, NegX = 1, PosX = 2, NegY = 3, PosY = 4,
            Normalize = false,
        });
        move.Bindings.Add(new Binding
        {
            Source = BindingSource.GamepadStick, Code = (uint)StickCode.Left, DeadZone = 0.25f,
            Invert = true, Device = 1,
        });
        set.Actions.Add(move);

        InputAction look = new InputAction();
        look.Name = "Look";
        look.Kind = ActionKind.Axis1D;
        look.Bindings.Add(new Binding
        {
            Source = BindingSource.MouseAxis, Code = (uint)MouseAxisCode.DeltaX, Scale = -1.0f,
        });
        look.Bindings.Add(new Binding
        {
            Source = BindingSource.TouchStick, RegionX = 0.5f, RegionY = 0.25f, RegionW = 0.5f,
            RegionH = 0.75f, StickRadius = 0.2f,
        });
        set.Actions.Add(look);

        map.Sets.Add(set);
    }

    private static void RoundTrip(InputMap source, InputMap target)
    {
        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        InputMapSerialization.SerializeInputMap(writer, source);
        Assert.True(writer.IsOk);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        InputMapSerialization.SerializeInputMap(reader, target);
        Assert.True(reader.IsOk);
    }

    [Fact]
    public void AMapSurvivesARoundTrip()
    {
        InputMap source = new InputMap();
        Populate(source);

        InputMap target = new InputMap();
        RoundTrip(source, target);

        Assert.Single(target.Sets);
        ActionSet set = target.Sets[0];
        Assert.Equal("Gameplay", set.Name);
        Assert.Equal(10, set.Priority);
        Assert.Equal(3, set.Actions.Count);

        InputAction jump = set.Actions[0];
        Assert.Equal("Jump", jump.Name);
        Assert.Equal(ActionKind.Button, jump.Kind);
        Assert.Equal(InteractionKind.Hold, jump.Interaction.Kind);
        Assert.Equal(0.5f, jump.Interaction.Seconds);
        Assert.Single(jump.Bindings);
        Assert.Equal(BindingSource.Key, jump.Bindings[0].Source);
        Assert.Equal(44u, jump.Bindings[0].Code);
        Assert.Equal(2u, jump.Bindings[0].Modifiers);

        InputAction move = set.Actions[1];
        Assert.Equal(ActionKind.Axis2D, move.Kind);
        Assert.Equal(3.0f, move.Processors.Sensitivity);
        Assert.Equal(6.0f, move.Processors.Gravity);
        Assert.True(move.Processors.Snap);
        Assert.Equal(2.0f, move.Processors.ResponseExponent);
        Assert.True(move.Processors.TimeScale);
        Assert.Equal(2, move.Bindings.Count);
        Assert.Equal(BindingSource.Composite2D, move.Bindings[0].Source);
        Assert.Equal(4u, move.Bindings[0].PosY);
        Assert.False(move.Bindings[0].Normalize);
        Assert.Equal(BindingSource.GamepadStick, move.Bindings[1].Source);
        Assert.Equal(0.25f, move.Bindings[1].DeadZone);
        Assert.True(move.Bindings[1].Invert);
        Assert.Equal(1, move.Bindings[1].Device);

        // The touch region, which is the half a v1 stream would not have carried.
        InputAction look = set.Actions[2];
        Assert.Equal(-1.0f, look.Bindings[0].Scale);
        Assert.Equal(BindingSource.TouchStick, look.Bindings[1].Source);
        Assert.Equal(0.5f, look.Bindings[1].RegionX);
        Assert.Equal(0.75f, look.Bindings[1].RegionH);
        Assert.Equal(0.2f, look.Bindings[1].StickRadius);
    }

    /// A stream stamped with any other version is REFUSED. The field list differs between
    /// versions, so reading on would decode the wrong ones into bindings that look perfectly
    /// plausible and are silently wrong.
    [Fact]
    public void AnotherVersionIsRefused()
    {
        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        uint notOurVersion = 1;
        SerializeValue(writer, "version", ref notOurVersion);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        InputMap target = new InputMap();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        InputMapSerialization.SerializeInputMap(reader, target);

        Assert.Empty(target.Sets);
        Assert.False(reader.IsOk);
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotSupported, error);
    }

    /// Copying is DEEP: the copy is what overrides are applied to, so the asset it came from has
    /// to be untouched by anything done to it.
    [Fact]
    public void CopyingIsDeep()
    {
        InputMap source = new InputMap();
        Populate(source);

        InputMap copy = new InputMap();
        source.CopyTo(copy);

        copy.Sets[0].Name = "Changed";
        copy.Sets[0].Actions[0].Bindings.Clear();

        Assert.Equal("Gameplay", source.Sets[0].Name);
        Assert.Single(source.Sets[0].Actions[0].Bindings);
    }
}
