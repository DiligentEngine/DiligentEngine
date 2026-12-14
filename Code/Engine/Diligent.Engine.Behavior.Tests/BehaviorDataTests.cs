using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// What the authored side of a behaviour carries: the values applied to a fresh object, the
/// replicated ones that travel with a networked entity, and what reaches disk.
public sealed class BehaviorDataTests
{
    /// The class's recorded default is applied, an override wins over it, and a name the class does
    /// not expose is ignored rather than written somewhere else.
    [Fact]
    public void ADefaultIsAppliedAnOverrideWinsAndAnUnknownNameIsIgnored()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb", BehaviorKind.Entity,
            ("worth", BehaviorValue.FromFloat(11.0f)),
            ("nowhere", BehaviorValue.FromFloat(3.0f)));
        EntityHandle byDefault = play.Add(orb, "default");
        EntityHandle overridden = play.Add(orb, "overridden");
        play.AttachedTo(overridden).SetOverride(BehaviorPropertyNames.HashOf("worth"),
            BehaviorValue.FromFloat(2.5f));

        play.Start();
        play.Step();

        Assert.Equal(11.0f, play.Instance<TestOrb>(byDefault).Worth);
        Assert.Equal(2.5f, play.Instance<TestOrb>(overridden).Worth);

        // The class exposes no "nowhere": nothing was written, and the behaviour runs on.
        Assert.False(play.AttachedTo(byDefault).Faulted);
        play.Stop();
    }

    /// An override is keyed by the name's hash, so setting the same name twice replaces it and a
    /// rename leaves a value that no longer matches anything.
    [Fact]
    public void AnOverrideIsKeyedByItsNameHash()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        AttachedBehavior attached = play.AttachedTo(entity);

        attached.SetOverride(BehaviorPropertyNames.HashOf("worth"),
            BehaviorValue.FromFloat(1.0f));
        attached.SetOverride(BehaviorPropertyNames.HashOf("worth"),
            BehaviorValue.FromFloat(4.0f));
        Assert.Single(attached.Overrides);
        Assert.Equal(4.0f, attached.FindOverride(BehaviorPropertyNames.HashOf("worth"))!
            .Value.AsFloat());

        attached.SetOverride(BehaviorPropertyNames.HashOf("renamed"),
            BehaviorValue.FromFloat(9.0f));
        Assert.Equal(2, attached.Overrides.Count);
        attached.RemoveOverride(BehaviorPropertyNames.HashOf("renamed"));
        Assert.Single(attached.Overrides);
        Assert.Null(attached.FindOverride(BehaviorPropertyNames.HashOf("renamed")));

        play.Start();
        play.Step();
        Assert.Equal(4.0f, play.Instance<TestOrb>(entity).Worth);
        play.Stop();
    }

    /// An entity-valued property is authored as a GUID and resolved in the scene as it is applied,
    /// which is the one place that knows both.
    [Fact]
    public void AnEntityValuedPropertyResolvesItsGuidInTheScene()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle friend = play.World.CreateEntity("friend");
        EntityHandle entity = play.Add(play.Class<TestPointer>("Game.Pointer"), "pointer");
        play.AttachedTo(entity).SetOverride(BehaviorPropertyNames.HashOf("friend"),
            BehaviorValue.FromEntityId(play.World.GetEntityId(friend)));

        play.Start();
        play.Step();
        Assert.Equal(friend, play.Instance<TestPointer>(entity).Friend);

        // A guid the scene does not have resolves to nothing rather than to another entity.
        EntityHandle stray = play.Add(play.Class<TestPointer>("Game.Pointer"), "stray");
        play.AttachedTo(stray).SetOverride(BehaviorPropertyNames.HashOf("friend"),
            BehaviorValue.FromEntityId(Guid.NewGuid()));
        play.Step();
        Assert.Equal(EntityHandle.Invalid, play.Instance<TestPointer>(stray).Friend);

        // An id stored as an ASSET still applies: that is what an override written before the
        // entity kind survived a read looks like, and it is the same slot.
        EntityHandle older = play.Add(play.Class<TestPointer>("Game.Pointer"), "older");
        play.AttachedTo(older).SetOverride(BehaviorPropertyNames.HashOf("friend"),
            BehaviorValue.FromAsset(play.World.GetEntityId(friend)));
        play.Step();
        Assert.Equal(friend, play.Instance<TestPointer>(older).Friend);
        play.Stop();
    }

    /// An authored entity reference keeps BOTH its guid and its kind through a round trip.
    ///
    /// The kind is what tells an entity reference from an asset one once it is in a file: read
    /// back as an Asset, the scene collects it as a reference to an asset that does not exist
    /// (project_health reports it dangling and the resource manager is asked to hold it), and it
    /// is written out again under `asset`. The guid is what the reference IS: an Entity value
    /// written from a live handle alone cannot name anything here, since this encoding has no
    /// scene to ask.
    [Fact]
    public void AnAuthoredEntityReferenceKeepsItsGuidAndItsKind()
    {
        Guid target = Guid.Parse("6f0b4e3c-2a11-4d5e-9c80-7b1a2d3e4f50");
        BehaviorValue written = BehaviorValue.FromEntityId(target);

        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            BehaviorValueIo.Serialize(writer, ref written);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BehaviorValue read = BehaviorValue.None;
        {
            BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
            BehaviorValueIo.Serialize(reader, ref read);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(BehaviorValueKind.Entity, read.Kind);
        Assert.Equal(target, read.AsAsset());

        // And an entity reference is not an asset reference: nothing collects it as one.
        List<Guid> assets = [];
        BehaviorPropertyOverride.CollectAssetIds(
            [new BehaviorPropertyOverride { Hash = 1, Value = read }], assets);
        Assert.Empty(assets);
    }

    /// A replicated property travels: the host writes its live value and a peer writes it into its
    /// own live instance.
    [Fact]
    public void AReplicatedPropertyTravelsToAPeersLiveInstance()
    {
        using BehaviorPlayScene host = new BehaviorPlayScene("host");
        using BehaviorPlayScene peer = new BehaviorPlayScene("peer");
        BehaviorClass hostClass = host.Class<TestOrb>("Game.Orb");
        BehaviorClass peerClass = peer.Class<TestOrb>("Game.Orb");
        EntityHandle sending = host.Add(hostClass, "orb");
        EntityHandle receiving = peer.Add(peerClass, "orb");
        host.Start();
        peer.Start();
        host.Step();
        peer.Step();

        TestOrb live = host.Instance<TestOrb>(sending);
        live.Worth = 17.0f;

        System.Collections.Generic.List<byte> state = [];
        Assert.True(((IReplicatedStateSource)host.Components).WriteReplicatedState(sending, state));
        Assert.NotEmpty(state);

        ((IReplicatedStateSource)peer.Components).ReadReplicatedState(receiving,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(state));
        Assert.Equal(17.0f, peer.Instance<TestOrb>(receiving).Worth);

        host.Stop();
        peer.Stop();
    }

    /// A value whose slot holds another class on this peer is ignored, so a value never reaches a
    /// different class; and one for a behaviour with no instance yet is kept as an override, so
    /// the instance made later starts at it.
    [Fact]
    public void AValueForAnotherClassIsIgnoredAndOneWithNoInstanceIsKept()
    {
        using BehaviorPlayScene host = new BehaviorPlayScene("host");
        EntityHandle sending = host.Add(host.Class<TestOrb>("Game.Orb"), "orb");
        host.Start();
        host.Step();
        host.Instance<TestOrb>(sending).Worth = 23.0f;

        System.Collections.Generic.List<byte> state = [];
        Assert.True(((IReplicatedStateSource)host.Components).WriteReplicatedState(sending, state));

        // A peer whose slot holds a different class: the entry matches nothing and is dropped.
        using BehaviorPlayScene other = new BehaviorPlayScene("other");
        EntityHandle pointer = other.Add(other.Class<TestPointer>("Game.Pointer"), "orb");
        other.Start();
        other.Step();
        ((IReplicatedStateSource)other.Components).ReadReplicatedState(pointer,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(state));
        Assert.Empty(other.AttachedTo(pointer).Overrides);

        // A peer that has not ticked yet: kept as an override, and applied when it does.
        using BehaviorPlayScene late = new BehaviorPlayScene("late");
        EntityHandle waiting = late.Add(late.Class<TestOrb>("Game.Orb"), "orb");
        ((IReplicatedStateSource)late.Components).ReadReplicatedState(waiting,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(state));
        Assert.Single(late.AttachedTo(waiting).Overrides);
        late.Start();
        late.Step();
        Assert.Equal(23.0f, late.Instance<TestOrb>(waiting).Worth);

        host.Stop();
        other.Stop();
        late.Stop();
    }

    /// An entity with no behaviours, or none replicated, sends nothing rather than an empty
    /// payload.
    [Fact]
    public void AnEntityWithNothingReplicatedSendsNothing()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle bare = play.World.CreateEntity("bare");
        EntityHandle pointer = play.Add(play.Class<TestPointer>("Game.Pointer"), "pointer");
        play.Start();
        play.Step();

        System.Collections.Generic.List<byte> state = [];
        Assert.False(((IReplicatedStateSource)play.Components).WriteReplicatedState(bare, state));
        Assert.False(((IReplicatedStateSource)play.Components)
            .WriteReplicatedState(pointer, state));
        play.Stop();
    }

    /// An attached behaviour and its overrides read back as written, which is what a saved scene
    /// and a prefab delta carry.
    [Fact]
    public void AnAttachedBehaviourAndItsOverridesReadBackAsWritten()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        EntityHandle entity = play.Add(orb, "orb");
        AttachedBehavior attached = play.AttachedTo(entity);
        attached.BehaviorClass.SetId(Guid.Parse("abf41c6a-3a62-4a4f-830f-47fb88f610ff"));
        attached.Enabled = false;
        attached.UpdateInterval = 0.25f;
        attached.SetOverride(BehaviorPropertyNames.HashOf("worth"),
            BehaviorValue.FromFloat(6.5f));
        attached.SetOverride(BehaviorPropertyNames.HashOf("label"),
            BehaviorValue.FromText("carried"));

        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            attached.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        AttachedBehavior read = new AttachedBehavior();
        {
            BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
            read.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(attached.BehaviorClass.Id, read.BehaviorClass.Id);
        Assert.False(read.Enabled);
        Assert.Equal(0.25f, read.UpdateInterval);
        Assert.Equal(2, read.Overrides.Count);
        Assert.Equal(6.5f,
            read.FindOverride(BehaviorPropertyNames.HashOf("worth"))!.Value.AsFloat());
        Assert.Equal("carried",
            read.FindOverride(BehaviorPropertyNames.HashOf("label"))!.Value.AsText());

        // The runtime half is transient: nothing of the live object is on the wire.
        Assert.Null(read.Instance);
        Assert.False(read.Started);
    }

    /// The scene's settings block reads back as written, as the scene's payload carries it.
    [Fact]
    public void TheSceneSettingsReadBackAsWritten()
    {
        SceneBehaviorSettings written = new SceneBehaviorSettings { Enabled = false };
        written.BehaviorClass.SetId(Guid.Parse("5d3e1a2b-8c4f-4e6a-9b7d-0f1e2d3c4b5a"));
        written.SetOverride(BehaviorPropertyNames.HashOf("title"),
            BehaviorValue.FromText("The Yard"));

        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            written.Serialize(writer);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SceneBehaviorSettings read = new SceneBehaviorSettings();
        {
            BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
            read.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(written.BehaviorClass.Id, read.BehaviorClass.Id);
        Assert.False(read.Enabled);
        Assert.Equal("The Yard",
            read.FindOverride(BehaviorPropertyNames.HashOf("title"))!.Value.AsText());
    }

    /// The block is addressable under the id a stored scene names it by.
    ///
    /// A scene's settings record carries the system's SettingsId, and both the reader and a
    /// settings animation track route a record back by asking the scene for that id. The block
    /// above round trips either way; without the id the record goes out under the empty string,
    /// which nothing claims, and the scene's behaviour and its overrides come back as an
    /// unresolved record of a system this build does not have.
    [Fact]
    public void TheSceneSettingsAreAddressableBySettingsId()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();

        Assert.Equal("sceneBehavior", play.Behaviors.SettingsId);
        Assert.Same(play.Behaviors, play.World.FindSystemBySettingsId("sceneBehavior"));
    }

    /// A cooked class asset builds the one the engine reads: its name, its kind, its profile label
    /// and its authored defaults, each with the hash the name gives.
    [Fact]
    public void ACookedClassBuildsTheOneTheEngineReads()
    {
        BehaviorClassSource source = new BehaviorClassSource
        {
            ClassName = "Holdout.Turret",
            SourceName = "Turret.cs",
            Kind = BehaviorKind.Entity,
        };
        source.Properties.Add(new BehaviorPropertyDescriptor
        {
            Name = "range",
            Kind = BehaviorValueKind.Float,
            Default = BehaviorValue.FromFloat(12.0f),
            Description = "How far it shoots",
            Replicated = true,
        });

        BehaviorClass built = new BehaviorClass();
        built.From(source);

        Assert.Equal("Holdout.Turret", built.ClassName);
        Assert.Equal(BehaviorKind.Entity, built.Kind);
        Assert.Equal("Turret.cs", built.SourceName);
        Assert.False(built.IsModule);

        // The profile keeps a stable label, the short name of the class.
        Assert.Equal("Behavior Turret", built.ProfileName);

        BehaviorPropertyDescriptor range = Assert.Single(built.Properties);
        Assert.Equal(BehaviorPropertyNames.HashOf("range"), range.Hash);
        Assert.Equal(12.0f, range.Default.AsFloat());
        Assert.Equal("How far it shoots", range.Description);
        Assert.True(range.Replicated);
        Assert.Same(range, built.FindProperty("range"));
        Assert.Null(built.FindProperty("nowhere"));

        // A record naming no class is a module, and its label still has something to say.
        BehaviorClass module = new BehaviorClass();
        module.From(new BehaviorClassSource { SourceName = "Shared.cs" });
        Assert.True(module.IsModule);
        Assert.Equal("Behavior", module.ProfileName);
    }
}
