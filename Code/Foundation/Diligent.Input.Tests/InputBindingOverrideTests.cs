using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Input.Tests;

/// The user rebind overlay.
///
/// The point of keeping it separate from the asset: restoring a default is DROPPING an override,
/// not remembering what the default was.
public class InputBindingOverrideTests
{
    private static void Populate(InputMap map)
    {
        ActionSet set = new ActionSet();
        set.Name = "Gameplay";

        InputAction jump = new InputAction();
        jump.Name = "Jump";
        jump.Bindings.Add(new Binding { Source = BindingSource.Key, Code = 44 });
        set.Actions.Add(jump);

        InputAction fire = new InputAction();
        fire.Name = "Fire";
        fire.Bindings.Add(new Binding { Source = BindingSource.MouseButton, Code = 1 });
        set.Actions.Add(fire);

        map.Sets.Add(set);
    }

    [Fact]
    public void AnOverrideReplacesAnActionsBindingsAndLeavesTheRest()
    {
        InputMap asset = new InputMap();
        Populate(asset);

        InputBindingOverrides overrides = new InputBindingOverrides();
        Binding[] rebind = [new Binding { Source = BindingSource.Key, Code = 99 }];
        overrides.Set("Gameplay", "Jump", rebind);

        // Applied to a COPY, so the asset stays as authored.
        InputMap live = new InputMap();
        asset.CopyTo(live);
        overrides.ApplyTo(live);

        ActionSet set = live.FindSet("Gameplay")!;
        Assert.Single(set.Actions[0].Bindings);
        Assert.Equal(99u, set.Actions[0].Bindings[0].Code);
        Assert.Equal(1u, set.Actions[1].Bindings[0].Code);
        Assert.Equal(44u, asset.FindSet("Gameplay")!.Actions[0].Bindings[0].Code);
    }

    /// Clearing an override restores the asset's bindings EXACTLY, because it never had to
    /// remember them: they were always still there.
    [Fact]
    public void ClearingAnOverrideRestoresTheDefault()
    {
        InputMap asset = new InputMap();
        Populate(asset);

        InputBindingOverrides overrides = new InputBindingOverrides();
        Binding[] rebind = [new Binding { Source = BindingSource.Key, Code = 99 }];
        overrides.Set("Gameplay", "Jump", rebind);
        overrides.Clear("Gameplay", "Jump");

        InputMap live = new InputMap();
        asset.CopyTo(live);
        overrides.ApplyTo(live);

        Assert.Empty(overrides.Overrides);
        Assert.Equal(44u, live.FindSet("Gameplay")!.Actions[0].Bindings[0].Code);
    }

    /// Setting the same action twice REPLACES rather than accumulating: rebinding is "these are
    /// the keys now", and a merge would leave a player guessing which old ones still work.
    [Fact]
    public void SettingTheSameActionTwiceReplaces()
    {
        InputBindingOverrides overrides = new InputBindingOverrides();
        Binding[] first = [new Binding { Source = BindingSource.Key, Code = 10 }];
        overrides.Set("Gameplay", "Jump", first);
        Binding[] second = [new Binding { Source = BindingSource.Key, Code = 20 }];
        overrides.Set("Gameplay", "Jump", second);

        Assert.Single(overrides.Overrides);
        Assert.Single(overrides.Overrides[0].Bindings);
        Assert.Equal(20u, overrides.Overrides[0].Bindings[0].Code);
    }

    /// An override naming something the map no longer has is IGNORED. A map edit is allowed to
    /// invalidate a rebind, and resurrecting a deleted action would be worse.
    [Fact]
    public void AnOverrideForSomethingGoneIsIgnored()
    {
        InputMap asset = new InputMap();
        Populate(asset);

        InputBindingOverrides overrides = new InputBindingOverrides();
        Binding[] rebind = [new Binding { Source = BindingSource.Key, Code = 99 }];
        overrides.Set("Vehicle", "Handbrake", rebind);
        overrides.Set("Gameplay", "Crouch", rebind);

        InputMap live = new InputMap();
        asset.CopyTo(live);
        overrides.ApplyTo(live);

        Assert.Single(live.Sets);
        Assert.Equal(2, live.FindSet("Gameplay")!.Actions.Count);
    }

    [Fact]
    public void TheOverlaySurvivesARoundTrip()
    {
        InputBindingOverrides overrides = new InputBindingOverrides();
        Binding[] rebind =
        [
            new Binding
            {
                Source = BindingSource.GamepadButton, Code = 3, Device = 2, DeadZone = 0.4f,
            },
        ];
        overrides.Set("Gameplay", "Jump", rebind);

        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        overrides.Serialize(writer);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        InputBindingOverrides restored = new InputBindingOverrides();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        restored.Serialize(reader);

        Assert.Single(restored.Overrides);
        Assert.Equal("Gameplay", restored.Overrides[0].SetName);
        Assert.Equal("Jump", restored.Overrides[0].ActionName);
        Assert.Equal(BindingSource.GamepadButton, restored.Overrides[0].Bindings[0].Source);
        Assert.Equal(2, restored.Overrides[0].Bindings[0].Device);
        Assert.Equal(0.4f, restored.Overrides[0].Bindings[0].DeadZone);
    }
}
