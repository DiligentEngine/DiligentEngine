namespace Diligent.Engine.Sequencing.Tests;

using System;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Resource;
using Xunit;
using static Diligent.Engine.Sequencing.Tests.SequenceStage;

/// The scene's player of sequences: plays step with the scene, report on the run's bus naming their
/// play, wait at holds, report to an owner or a bound actor, and end on a stop or the scene
/// stopping.
public sealed class SequenceSystemTests
{
    /// A game names a sequence by its content path, as it names a sound: the play is the asset's,
    /// reported under its id, and a path that names no sequence starts nothing.
    [Fact]
    public void APlayByPathPlaysTheSequenceThePathNames()
    {
        const string Root = "scratch_sequence_by_path";
        _ = FileSystem.RemoveDirectoryRecursive(Root);
        _ = FileSystem.CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            SequenceResources.RegisterAll(serializables);
            Diligent.VFS.NativeFileSystem mount = new Diligent.VFS.NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            Diligent.Content.ContentDatabase database = new Diligent.Content.ContentDatabase(
                mount, serializers, "asset", serializables);
            Diligent.Content.Instance intro = database.RootGroup.CreateInstance("intro",
                "Diligent.Sequencing.Resource.SequenceSource")!;
            SequenceSource source = new SequenceSource { Sequence = Walk().Sequence };
            Assert.True(intro.WriteObject(source).IsOk);
            using Diligent.Resource.ResourceManager manager =
                new Diligent.Resource.ResourceManager(database, null);
            manager.AddFactory(new SequenceFactory());

            using SequenceStage stage = new SequenceStage();
            stage.Sequences.ResolveResources(manager);
            uint play = stage.Sequences.Play("intro");
            Assert.NotEqual(0u, play);
            Assert.True(stage.Sequences.Find(play)!.Bind("Actor", stage.Actor));
            stage.Frame(0.5f);
            Assert.True(Near(stage.X, 5.0f));
            Assert.Equal(intro.Id, stage.Heard[0].Notice.Sequence);

            Assert.Equal(0u, stage.Sequences.Play("missing"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void APlayStepsWithTheSceneAndReportsOnTheRunsBusNamingItsPlay()
    {
        SequenceResource walk = Walk();
        using SequenceStage stage = new SequenceStage();
        Guid id = Id(0x51);
        uint play = stage.Sequences.Play(walk, id);
        Assert.NotEqual(0u, play);
        Diligent.Sequencing.SequencePlay? running = stage.Sequences.Find(play);
        Assert.NotNull(running);
        Assert.True(running.Bind("Actor", stage.Actor));

        stage.Frame(0.5f);
        Assert.True(Near(stage.X, 5.0f));
        stage.Frame(0.75f);
        Assert.True(Near(stage.X, 10.0f));
        Assert.True(stage.Sequences.Find(play) == null, "finished and let go");
        Assert.Equal(0, stage.Sequences.PlayCount);

        Assert.Equal(2, stage.Heard.Count);
        Assert.Equal(SequenceEvents.EventBus, stage.Heard[0].Event);
        Assert.Equal((int)play, stage.Heard[0].Notice.Play);
        Assert.Equal(id, stage.Heard[0].Notice.Sequence);
        Assert.Equal("cue", stage.Heard[0].Notice.Name);
        Assert.Equal("gate", stage.Heard[0].Notice.Value);
        Assert.Equal(SequenceEvents.FinishedBus, stage.Heard[1].Event);
        Assert.Equal((int)play, stage.Heard[1].Notice.Play);
    }

    [Fact]
    public void AHoldIsReportedAndThePlayWaitsThereUntilResumed()
    {
        SequenceResource walk = Walk(false, true);
        using SequenceStage stage = new SequenceStage();
        uint play = stage.Sequences.Play(walk, Id(1));
        _ = stage.Sequences.Find(play)!.Bind("Actor", stage.Actor);
        stage.Frame(0.5f);
        Assert.Single(stage.Heard);
        Assert.Equal(SequenceEvents.HeldBus, stage.Heard[0].Event);
        Assert.Equal("line", stage.Heard[0].Notice.Name);
        stage.Frame(1.0f);
        Assert.True(Near(stage.X, 2.5f));
        stage.Sequences.Find(play)!.Resume();
        stage.Frame(0.25f);
        Assert.True(Near(stage.X, 5.0f));
    }

    [Fact]
    public void AnOwnedPlayReportsToItsOwnerABoundEventTrackToItsActor()
    {
        SequenceResource walk = Walk(true);
        using SequenceStage stage = new SequenceStage();
        EntityEventLog log = new EntityEventLog();
        stage.World.AddEntityEventSink(log);
        EntityHandle director = stage.World.CreateEntity("Director");
        uint play = stage.Sequences.Play(walk, Id(3), SequenceFinish.Release, director);
        _ = stage.Sequences.Find(play)!.Bind("Actor", stage.Actor);
        stage.Frame(1.5f);

        Assert.Equal(2, log.Entries.Count);
        Assert.True(log.Entries[0].Target == stage.Actor,
            "the cue's track is bound to the actor");
        Assert.Equal(SequenceEvents.Event, log.Entries[0].Name);
        Assert.Equal(2, log.Entries[0].Args);
        Assert.Equal("cue", log.Entries[0].First);
        Assert.Equal(director, log.Entries[1].Target);
        Assert.Equal(SequenceEvents.Finished, log.Entries[1].Name);
        Assert.True(stage.Heard.Count == 0, "nothing on the bus");
        stage.World.RemoveEntityEventSink(log);
    }

    [Fact]
    public void StoppingLetsGoRestoringWhenTheFinishAsksAndTheSceneStoppingStopsAll()
    {
        SequenceResource walk = Walk();
        using SequenceStage stage = new SequenceStage();
        uint restored = stage.Sequences.Play(walk, Id(5), SequenceFinish.Restore);
        _ = stage.Sequences.Find(restored)!.Bind("Actor", stage.Actor);
        stage.Frame(0.5f);
        Assert.True(Near(stage.X, 5.0f));
        stage.Sequences.Stop(restored);
        Assert.True(Near(stage.X, 0.0f));
        Assert.Null(stage.Sequences.Find(restored));

        uint kept = stage.Sequences.Play(walk, Id(7));
        _ = stage.Sequences.Find(kept)!.Bind("Actor", stage.Actor);
        stage.Frame(0.5f);
        stage.World.Stop();
        Assert.Equal(0, stage.Sequences.PlayCount);
        Assert.True(Near(stage.X, 5.0f), "released: what moved stays");
    }

    [Fact]
    public void AFinishIsNamedForCallers()
    {
        Assert.Equal(SequenceFinish.Hold, SequenceSystem.ParseFinish("hold"));
        Assert.Equal(SequenceFinish.Restore, SequenceSystem.ParseFinish("restore"));
        Assert.Equal(SequenceFinish.Release, SequenceSystem.ParseFinish("release"));
        Assert.Equal(SequenceFinish.Release, SequenceSystem.ParseFinish("anything else"));
    }

    /// A play handle answers nothing once its play has ended or its scene is gone.
    [Fact]
    public void APlayHandleIsHarmlessOnceItsPlayHasEnded()
    {
        SequenceResource walk = Walk();
        using SequenceStage stage = new SequenceStage();
        Engine.Sequencing.SequencePlay handle =
            new Engine.Sequencing.SequencePlay(stage.World, stage.Sequences.Play(walk, Id(9)));
        Assert.True(handle.Bind("Actor", stage.Actor));
        Assert.True(handle.IsPlaying);
        stage.Frame(0.5f);
        Assert.True(Near(handle.Time, 0.5f) && Near(handle.Duration, 1.0f));
        handle.Stop();
        Assert.False(handle.IsPlaying);
        Assert.False(handle.Bind("Actor", stage.Actor));
        Assert.Equal(0.0f, handle.Time);
        Assert.True(!new Engine.Sequencing.SequencePlay().IsPlaying, "no play at all");
    }

    [Fact]
    public void AComponentAutoplaysWithItsCastAndReportsToItsEntity()
    {
        SequenceResource walk = Walk();
        using SequenceStage stage = new SequenceStage();
        EntityEventLog log = new EntityEventLog();
        stage.World.AddEntityEventSink(log);
        SequenceComponentManager? components =
            stage.World.GetSystem<SequenceComponentManager>();
        Assert.NotNull(components);
        EntityHandle stageEntity = stage.World.CreateEntity("Stage");
        ref SequenceComponent c = ref components.Add(stageEntity);
        c.Sequence.SetDirect(walk);
        c.Cast!.Add(new SequenceCastEntry("Actor",
            new EntityRef(stage.World.GetEntityId(stage.Actor)), false));

        // Started and stepped in the same frame.
        stage.Frame(0.5f);
        Assert.NotEqual(0u, components.Get(stageEntity).PlayId);
        Assert.True(Near(stage.X, 5.0f));
        stage.Frame(1.0f);
        Assert.True(Near(stage.X, 10.0f));
        Assert.True(components.Get(stageEntity).PlayId != 0,
            "forgotten at the next update, once the play has left");
        stage.Frame(0.1f);
        Assert.Equal(0u, components.Get(stageEntity).PlayId);

        Assert.True(log.Entries.Count == 2,
            "the unbound cue and the end, to the component's entity");
        Assert.Equal(stageEntity, log.Entries[0].Target);
        Assert.Equal(SequenceEvents.Finished, log.Entries[1].Name);
        Assert.Empty(stage.Heard);
        stage.World.RemoveEntityEventSink(log);
    }

    [Fact]
    public void AComponentPlaysOnItsOwnEntityRestartsAndStopsOnRequestAndStopsWithItsEntity()
    {
        SequenceResource walk = Walk();
        using SequenceStage stage = new SequenceStage();
        SequenceComponentManager components =
            stage.World.GetSystem<SequenceComponentManager>()!;
        ref SequenceComponent c = ref components.Add(stage.Actor);
        c.Sequence.SetDirect(walk);
        c.Autoplay = false;
        c.Finish = SequenceFinish.Restore;

        // This entity.
        c.Cast!.Add(new SequenceCastEntry("Actor", new EntityRef(), true));

        stage.Frame(0.5f);
        Assert.True(components.Get(stage.Actor).PlayId == 0, "no autoplay");
        components.Edit(stage.Actor).Play();
        stage.Frame(0.25f);
        Assert.True(Near(stage.X, 2.5f));

        // Again: from the start.
        components.Edit(stage.Actor).Play();
        stage.Frame(0.25f);
        Assert.True(Near(stage.X, 2.5f));
        components.Edit(stage.Actor).Stop();
        stage.Frame(0.1f);
        Assert.Equal(0u, components.Get(stage.Actor).PlayId);
        Assert.True(Near(stage.X, 0.0f), "restored");

        components.Edit(stage.Actor).Play();
        stage.Frame(0.25f);
        uint running = components.Get(stage.Actor).PlayId;
        Assert.NotNull(stage.Sequences.Find(running));
        stage.World.SetActive(stage.Actor, false);
        Assert.True(stage.Sequences.Find(running) == null,
            "disabling the entity stops it");

        stage.World.SetActive(stage.Actor, true);
        components.Edit(stage.Actor).Play();
        stage.Frame(0.25f);
        uint again = components.Get(stage.Actor).PlayId;
        Assert.NotNull(stage.Sequences.Find(again));
        stage.World.DestroyEntity(stage.Actor);
        Assert.True(stage.Sequences.Find(again) == null,
            "destroying the entity stops it");
    }

    [Fact]
    public void AComponentsSettingsAndCastReadBackAsWritten()
    {
        SequenceComponent written = new SequenceComponent { Cast = [] };
        written.Sequence.SetId(Id(9));
        written.Cast.Add(new SequenceCastEntry("Mentor", new EntityRef(Id(11)), false));
        written.Cast.Add(new SequenceCastEntry("Stage", new EntityRef(), true));
        written.Autoplay = false;
        written.Speed = 0.5f;
        written.Loop = true;
        written.Finish = SequenceFinish.Hold;

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            written.Serialize(writer);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        SequenceComponent read = new SequenceComponent { Cast = [] };
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            read.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(Id(9), read.Sequence.Id);
        Assert.Equal(2, read.Cast!.Count);
        Assert.True((read.Cast[0].Name == "Mentor") && (read.Cast[0].Entity.Id == Id(11)));
        Assert.True(read.Cast[1].Self);
        Assert.False(read.Autoplay);
        Assert.True(Near(read.Speed, 0.5f));
        Assert.True(read.Loop);
        Assert.Equal(SequenceFinish.Hold, read.Finish);
    }
}
