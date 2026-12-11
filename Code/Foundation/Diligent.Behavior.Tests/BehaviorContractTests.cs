using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Behavior.Tests;

/// The contract a game's classes derive from: what a behaviour listens for, what it exposes, the
/// registry a host makes it through, and the value all three carry.
///
/// WRITTEN, NOT TRANSLATED, with the user's leave (decision 34): the Beef's behaviour suite stands
/// on a script backend this port does not have, and only its native cases had a shape to carry
/// over. Those are in the engine half, where the system that drives them lives.
public sealed class BehaviorContractTests
{
    /// A behaviour hears a message it subscribed to, under the name it used, and nothing else.
    /// This is the gate the Beef got by harvesting handler names at cook time.
    [Fact]
    public void ABehaviourHearsWhatItSubscribedToAndNothingElse()
    {
        Probe probe = new Probe();
        probe.OnStart();

        Assert.True(probe.Messages.Handles("ping"));
        Assert.False(probe.Messages.Handles("pong"));
        Assert.Equal("ping,hurt", string.Join(',', probe.Messages.Names));

        Assert.True(probe.Messages.Deliver("ping", BehaviorValue.FromInt(4)));
        Assert.Equal(4, probe.Pinged);
        Assert.False(probe.Messages.Deliver("pong", BehaviorValue.None));
        Assert.Equal(4, probe.Pinged);

        // Subscribing again under the same name replaces the handler rather than adding a second.
        probe.Messages.Subscribe("ping", _ => probe.Pinged = 99);
        Assert.Equal(2, probe.Messages.Count);
        _ = probe.Messages.Deliver("ping", BehaviorValue.None);
        Assert.Equal(99, probe.Pinged);

        probe.Messages.Unsubscribe("ping");
        Assert.False(probe.Messages.Handles("ping"));
        Assert.Single(probe.Messages.Names);
    }

    /// A tunable is read and written through the binding the class handed over, and a property's
    /// hash is the text hash, so an authored override keyed by name finds it.
    [Fact]
    public void ATunableIsReadAndWrittenThroughItsBindingAndKeyedByItsNameHash()
    {
        Probe probe = new Probe();
        probe.OnStart();

        Assert.Equal(2, probe.Properties.Count);
        Assert.True(probe.Properties.TryRead("worth", out BehaviorValue worth));
        Assert.Equal(5.0f, worth.AsFloat());

        Assert.True(probe.Properties.TryWrite("worth", BehaviorValue.FromFloat(8.0f)));
        Assert.Equal(8.0f, probe.Worth);

        // A name the class does not expose: the caller is told rather than the write going
        // nowhere.
        Assert.False(probe.Properties.TryWrite("spin", BehaviorValue.FromFloat(2.0f)));
        Assert.Equal(1.0f, probe.Spin);

        BehaviorPropertyBinding binding = probe.Properties.Find("worth")!;
        Assert.Equal(Hashing.HashText("worth"), binding.Hash);
        Assert.Same(binding, probe.Properties.FindByHash(Hashing.HashText("worth")));
        Assert.Null(probe.Properties.FindByHash(Hashing.HashText("worthless")));

        // Which ones travel with a networked entity is the class's to say.
        Assert.True(binding.Replicated);
        Assert.False(probe.Properties.Find("label")!.Replicated);
    }

    /// A fault keeps the FIRST reason, because the engine disables the behaviour on it and a later
    /// call must not overwrite what the log will say.
    [Fact]
    public void AFaultKeepsItsFirstReason()
    {
        Probe probe = new Probe();
        Assert.False(probe.IsFaulted);
        Assert.Empty(probe.FaultReason);

        probe.Fault("hurt past mending");
        probe.Fault("and again");
        Assert.True(probe.IsFaulted);
        Assert.Equal("hurt past mending", probe.FaultReason);

        // An empty reason still faults it: a class that faulted without saying why is still
        // disabled.
        Probe bare = new Probe();
        bare.Fault(string.Empty);
        Assert.True(bare.IsFaulted);
        Assert.Equal("faulted", bare.FaultReason);
    }

    /// The registry makes a class by the name an asset uses, answers its kind by asking the object
    /// it made, and forgets one source without touching another: the editor dropping a rebuilt
    /// game assembly.
    [Fact]
    public void TheRegistryMakesByNameAnswersTheKindAndForgetsOneSource()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        ulong game = registry.BeginSource();
        ulong plugin = registry.BeginSource();
        Assert.NotEqual(game, plugin);

        registry.Register<Probe>("Game.Probe", game);
        registry.Register<Level>("Game.Level", game);
        registry.Register<Runner>("Plugin.Runner", plugin);

        Assert.True(registry.Knows("Game.Probe"));
        Assert.Equal(3, registry.Count);
        Assert.IsType<Probe>(registry.Create("Game.Probe"));
        Assert.Null(registry.Create("Game.Nowhere"));

        Assert.Equal(BehaviorKind.Entity, registry.KindOf("Game.Probe"));
        Assert.Equal(BehaviorKind.Scene, registry.KindOf("Game.Level"));
        Assert.Equal(BehaviorKind.Run, registry.KindOf("Plugin.Runner"));
        Assert.Equal(BehaviorKind.None, registry.KindOf("Game.Nowhere"));

        // Two objects of one class are two objects: a registration is a factory, not an instance.
        Assert.NotSame(registry.Create("Game.Probe"), registry.Create("Game.Probe"));

        Assert.Equal(2, registry.Forget(game));
        Assert.False(registry.Knows("Game.Probe"));
        Assert.True(registry.Knows("Plugin.Runner"));

        // The host's own registrations carry no source and are not forgotten this way.
        registry.Register<Probe>("Engine.Probe");
        Assert.Equal(0, registry.Forget(0));
        Assert.True(registry.Knows("Engine.Probe"));
    }

    /// A value round trips through the wire format, kind by kind, which is the format an asset's
    /// default and a replicated entry share.
    [Fact]
    public void AValueRoundTripsThroughTheWireFormatKindByKind()
    {
        using Scene scene = new Scene("values");
        EntityHandle entity = scene.CreateEntity("target");

        BehaviorValue[] written =
        [
            BehaviorValue.None,
            BehaviorValue.FromBool(true),
            BehaviorValue.FromInt(-7),
            BehaviorValue.FromFloat(2.5f),
            BehaviorValue.FromText("carried"),
            BehaviorValue.FromAsset(Guid.Parse("abf41c6a-3a62-4a4f-830f-47fb88f610ff")),
            BehaviorValue.FromFloat3(new Float3(1, 2, 3)),
            BehaviorValue.FromFloat4(new Float4(4, 5, 6, 7)),
            BehaviorValue.FromEntity(entity),
        ];

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        foreach (BehaviorValue value in written)
        {
            BehaviorValueIo.Write(writer, value, scene);
        }

        Assert.True(writer.IsOk);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinaryReader reader = new BinaryReader(stream);
        List<BehaviorValue> read = [];
        for (int i = 0; i < written.Length; i++)
        {
            Assert.True(BehaviorValueIo.Read(reader, scene, out BehaviorValue value));
            read.Add(value);
        }

        Assert.Equal(written.Length, read.Count);
        Assert.True(read[0].IsNone);
        Assert.True(read[1].AsBool());
        Assert.Equal(-7, read[2].AsInt());
        Assert.Equal(2.5f, read[3].AsFloat());
        Assert.Equal("carried", read[4].AsText());
        Assert.Equal(written[5].AsAsset(), read[5].AsAsset());
        Assert.Equal(new Float3(1, 2, 3), read[6].AsFloat3());
        Assert.Equal(new Float4(4, 5, 6, 7), read[7].AsFloat4());

        // An entity goes as its scene guid and comes back as a handle to the same entity, which is
        // what makes a replicated reference mean anything on another machine.
        Assert.Equal(entity, read[8].AsEntity());
    }

    /// Reading what a value is as something else answers a default rather than throwing: a
    /// payload is read by whoever knows what it is, and one that guesses wrong gets nought.
    [Fact]
    public void ReadingAValueAsAnotherKindAnswersADefault()
    {
        Assert.Equal(0, BehaviorValue.FromText("12").AsInt());
        Assert.Equal(0.0f, BehaviorValue.FromEntity(EntityHandle.Invalid).AsFloat());
        Assert.Empty(BehaviorValue.FromFloat(1.0f).AsText());
        Assert.True(BehaviorValue.FromFloat(0.5f).AsBool());
        Assert.False(BehaviorValue.FromFloat(0.0f).AsBool());
        Assert.True(BehaviorValue.FromText("something").AsBool());
        Assert.False(BehaviorValue.FromText(string.Empty).AsBool());
        Assert.False(BehaviorValue.None.AsBool());

        // Equality is by kind AND value, so an override comparing itself to a default is not
        // fooled by two kinds that read the same number.
        Assert.NotEqual(BehaviorValue.FromInt(1), BehaviorValue.FromFloat(1.0f));
        Assert.Equal(BehaviorValue.FromInt(1), BehaviorValue.FromInt(1));
    }

    /// An entity's behaviour with no sink wired in sends nothing rather than faulting: a bare
    /// object in a test is a legitimate thing to have.
    [Fact]
    public void ABareObjectSendsNothingAndFindsNoService()
    {
        Probe probe = new Probe();
        probe.Send(EntityHandle.Invalid, "ping");
        Assert.Null(probe.FindService<Probe>());
        Assert.Equal(EntityHandle.Invalid, probe.Entity);
        Assert.Null(probe.Scene);
    }

    /// An entity's behaviour: a tunable of its own, a field that is not one, and two messages.
    private sealed class Probe : EntityBehavior
    {
        public float Worth = 5.0f;

        public float Spin = 1.0f;

        public string Label = string.Empty;

        public int Pinged;

        public override void OnStart()
        {
            Properties.Bind("worth", () => Worth, value => Worth = value, replicated: true);
            Properties.Bind("label", () => Label, value => Label = value);
            Messages.Subscribe("ping", value => Pinged += (int)value.AsInt());
            Messages.Subscribe("hurt", value =>
            {
                if (value.AsInt() > 10)
                {
                    Fault("hurt past mending");
                }
            });
        }
    }

    private sealed class Level : SceneBehavior
    {
    }

    private sealed class Runner : RunBehavior
    {
    }
}
