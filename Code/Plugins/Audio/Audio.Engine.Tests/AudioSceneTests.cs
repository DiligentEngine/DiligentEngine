using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// The scene integration, headless: what starts on a scene start, what the per frame sync pushes,
/// what a finished voice leaves behind, and how the group follows the simulation.
[Collection("EngineAudio")]
public sealed class AudioSceneTests
{
    [Fact]
    public void AutoplaySourcesStartWhereTheyWereAuthored()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(3.0f, 1.0f, -2.0f));
        play.Start();

        Assert.True(play.Sources.Has(entity));
        ref readonly AudioSourceComponent component = ref play.Sources.Get(entity);
        Assert.True(component.Voice.IsValid);
        Assert.True(play.Engine.IsPlaying(component.Voice));
        Assert.NotEqual(0ul, play.Audio.SceneGroup);

        Assert.True(play.Engine.GetVoiceStatus(component.Voice, out VoiceStatus status));
        Assert.True(status.Spatial);
        Assert.True(Near(status.Position.X, 3.0f));
        Assert.True(Near(status.Position.Z, -2.0f));

        // Stopping the scene tears the group down, which frees the voice, and the component's
        // handle clears with it.
        VoiceHandle handle = component.Voice;
        play.Scene.Stop();
        Assert.False(play.Sources.Get(entity).Voice.IsValid);
        Assert.False(play.Engine.IsValidHandle(handle));
        Assert.Equal(0ul, play.Audio.SceneGroup);
    }

    /// A source added while the scene runs, as a spawned prefab's is, starts on its first frame
    /// when it plays on its own; one added inactive waits for its activation; one that does not
    /// play on its own stays quiet.
    [Fact]
    public void ASourceAddedWhileTheSceneRunsStartsWhenItPlaysOnItsOwn()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        play.Start();
        play.Frame();

        EntityHandle spawned = play.AddSource(clip, new Float3(1.0f, 0.0f, 0.0f), loop: false);
        EntityHandle quiet = play.AddSource(clip, new Float3(2.0f, 0.0f, 0.0f), autoPlay: false);
        EntityHandle hidden = play.AddSource(clip, new Float3(3.0f, 0.0f, 0.0f), loop: false);
        play.Scene.SetActive(hidden, false);
        play.Frame();

        Assert.True(play.Engine.IsPlaying(play.Sources.Get(spawned).Voice));
        Assert.False(play.Sources.Get(quiet).Voice.IsValid);
        Assert.False(play.Sources.Get(hidden).Voice.IsValid);

        play.Scene.SetActive(hidden, true);
        play.Frame();
        Assert.True(play.Engine.IsPlaying(play.Sources.Get(hidden).Voice));

        // Once: a source that has had its start is not started again.
        VoiceHandle first = play.Sources.Get(spawned).Voice;
        play.Frame();
        Assert.Equal(first, play.Sources.Get(spawned).Voice);
    }

    /// A sound that does not loop keeps a transient entity above it while its voice plays, and
    /// the entity goes once the voice has ended.
    [Fact]
    public void ASoundKeepsItsTransientEntityUntilItEnds()
    {
        using AudioPlayScene play = new AudioPlayScene();
        TransientComponentManager transients = play.Scene.AddSystem<TransientComponentManager>();
        AudioClip clip = AudioPlayScene.AddClip(0.25f);
        EntityHandle root = play.Scene.CreateEntity("hit");
        _ = transients.Add(root);
        EntityHandle sound = play.AddSource(clip, new Float3(0.0f, 0.0f, 0.0f), loop: false);
        play.Scene.SetParent(sound, root);
        play.Start();

        Assert.True(play.Audio.AsPlayback!.IsPlaying(sound));
        play.Frame(0.1f);
        Assert.True(play.Scene.IsValid(root));
        for (int i = 0; (i < 20) && play.Scene.IsValid(root); i++)
        {
            play.Frame(0.1f);
        }

        Assert.False(play.Scene.IsValid(root));
    }

    /// A source that goes while the scene plays (its entity destroyed, or the component taken off)
    /// stops its voice then, not at the scene's end.
    [Fact]
    public void ADestroyedEntitysOrARemovedComponentsVoiceStopsAtOnce()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle doomed = play.AddSource(clip, new Float3(1.0f, 0.0f, 0.0f));
        EntityHandle stripped = play.AddSource(clip, new Float3(-1.0f, 0.0f, 0.0f));
        play.Start();
        play.Frame();

        VoiceHandle a = play.Sources.Get(doomed).Voice;
        VoiceHandle b = play.Sources.Get(stripped).Voice;
        Assert.True(play.Engine.IsPlaying(a));
        Assert.True(play.Engine.IsPlaying(b));

        play.Scene.DestroyEntity(doomed);
        play.Frame();
        Assert.False(play.Engine.IsPlaying(a));
        Assert.True(play.Engine.IsPlaying(b));

        play.Sources.RemoveComponent(stripped);
        play.Frame();
        Assert.False(play.Engine.IsPlaying(b));

        // Past the stop fade, both slots are free.
        play.Frame(0.1f);
        Assert.Equal(0, play.Engine.ActiveVoiceCount);
    }

    [Fact]
    public void ThePerFrameSyncPushesPositionAndVelocity()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(0.0f, 0.0f, 0.0f));
        play.Start();

        // Primes the previous position.
        play.Frame();

        // One unit of x over one frame at sixty hertz is sixty units a second.
        play.Scene.SetLocalPosition(entity, new Float3(1.0f, 0.0f, 0.0f));
        play.Frame();

        Assert.True(play.Sources.Has(entity));
        ref readonly AudioSourceComponent component = ref play.Sources.Get(entity);
        Assert.True(play.Engine.GetVoiceStatus(component.Voice, out VoiceStatus status));
        Assert.True(Near(status.Position.X, 1.0f));
        Assert.True(Near(component.PreviousPosition.X, 1.0f));
        Assert.True(component.HasPreviousPosition);
    }

    [Fact]
    public void PausingTheSimulationPausesTheScenesGroup()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        _ = play.AddSource(clip, new Float3(0, 0, 0));
        play.Start();
        play.Frame();
        Assert.False(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup));

        play.Scene.SetSimulationEnabled(false);
        play.Frame();
        Assert.True(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup));

        play.Scene.SetSimulationEnabled(true);
        play.Frame();
        Assert.False(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup));
    }

    /// No time passing in the scene (a game's pause, a time scale of nought) holds its voices,
    /// though its simulation stays on; time again resumes them.
    [Fact]
    public void NoTimePassingInTheSceneHoldsItsVoicesAndTimeAgainResumesThem()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        _ = play.AddSource(clip, new Float3(0, 0, 0));
        play.Start();
        play.Frame();
        Assert.False(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup));

        play.Frame(0.0f);
        Assert.True(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup), "held with no time");
        play.Frame(0.0f);
        Assert.True(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup), "still held");

        play.Frame();
        Assert.False(play.Engine.IsSceneGroupPaused(play.Audio.SceneGroup),
            "resumed with time");
    }

    [Fact]
    public void AFinishedOneShotReapsAndClearsTheHandle()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(0.1f);
        EntityHandle entity = play.AddSource(clip, new Float3(0, 0, 0), true, false);
        play.Start();

        Assert.True(play.Sources.Has(entity));
        Assert.True(play.Sources.Get(entity).Voice.IsValid);

        for (int i = 0; (i < 30) && play.Sources.Get(entity).Voice.IsValid; i++)
        {
            play.Frame(0.05f);
        }

        Assert.False(play.Sources.Get(entity).Voice.IsValid);
        Assert.Equal(0, play.Engine.ActiveVoiceCount);
    }

    [Fact]
    public void TheComponentControlSurfaceDrivesTheVoice()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(1, 2, 3), false);
        play.Start();

        Assert.True(play.Sources.Has(entity));

        // No automatic playback.
        Assert.False(play.Sources.Get(entity).Voice.IsValid);

        Assert.True(play.Audio.Play(entity).IsValid);
        Assert.True(play.Audio.IsPlaying(entity));

        play.Audio.SetPaused(entity, true);
        Assert.False(play.Audio.IsPlaying(entity));
        play.Audio.SetPaused(entity, false);
        Assert.True(play.Audio.IsPlaying(entity));

        play.Audio.Stop(entity);
        Assert.False(play.Sources.Get(entity).Voice.IsValid);
        play.Frame(0.1f);
        Assert.Equal(0, play.Engine.ActiveVoiceCount);

        // An entity without a source is inert rather than a fault.
        EntityHandle bare = play.Scene.CreateEntity("bare");
        Assert.False(play.Audio.Play(bare).IsValid);
        Assert.False(play.Audio.IsPlaying(bare));
    }

    /// A sound that follows the game while it plays (a wind rising with the rider's speed): a
    /// source's volume and pitch were read only when it started.
    [Fact]
    public void APlayingSourcesVolumeAndPitchChangeLiveAndKeepForItsNextPlay()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(0, 0, 0), false);
        play.Start();

        Assert.True(play.Sources.Has(entity));
        VoiceHandle voice = play.Audio.Play(entity);
        Assert.True(voice.IsValid);

        play.Audio.SetVolume(entity, 0.25f, 0.0f);
        play.Audio.SetPitch(entity, 1.5f, 0.0f);
        play.Frame();
        Assert.True(play.Engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(Near(status.Volume, 0.25f));
        Assert.True(Near(status.Pitch, 1.5f));

        // Kept for the next play.
        Assert.True(Near(play.Sources.Get(entity).Volume, 0.25f));
        Assert.True(Near(play.Sources.Get(entity).Pitch, 1.5f));

        // Stopped, it changes only the component; the next play starts there.
        play.Audio.Stop(entity);
        play.Audio.SetVolume(entity, 0.6f, 0.0f);
        VoiceHandle again = play.Audio.Play(entity);
        Assert.True(again.IsValid);
        Assert.True(play.Engine.GetVoiceStatus(again, out VoiceStatus restarted));
        Assert.True(Near(restarted.Volume, 0.6f));

        // An entity without a source is inert.
        play.Audio.SetVolume(play.Scene.CreateEntity("bare"), 0.5f, 0.0f);
    }

    [Fact]
    public void TheFirstActiveListenerDrivesTheScenesPose()
    {
        using AudioPlayScene play = new AudioPlayScene();

        EntityHandle inactive = play.Scene.CreateEntity("inactive-listener");
        play.Listeners.Add(inactive).IsActive = false;
        play.Scene.SetLocalPosition(inactive, new Float3(100.0f, 0.0f, 0.0f));

        EntityHandle listener = play.Scene.CreateEntity("listener");
        _ = play.Listeners.Add(listener);
        play.Scene.SetLocalPosition(listener, new Float3(5.0f, 2.0f, 0.0f));

        play.Start();
        play.Frame();

        Assert.True(play.Audio.ListenerValid);

        // The inactive one is skipped.
        Assert.True(Near(play.Audio.ListenerPosition.X, 5.0f));

        // An identity orientation faces negative z.
        Assert.True(Near(play.Audio.ListenerForward.Z, -1.0f));
        Assert.True(Near(play.Audio.ListenerUp.Y, 1.0f));

        // The velocity comes from the transform delta: six tenths over a sixtieth of a second is
        // thirty six units a second.
        play.Scene.SetLocalPosition(listener, new Float3(5.6f, 2.0f, 0.0f));
        play.Frame();
        Assert.True(Near(play.Audio.ListenerVelocity.X, 36.0f, 0.5f));
    }

    /// FOUR emitters sharing one clip, started in the same instant, are four voices. The one shot
    /// merge window would otherwise collapse them and leave three gizmos silent, so this runs with a
    /// REAL window rather than the fixture's default of none.
    [Fact]
    public void SourcesSharingOneClipEachGetTheirOwnVoice()
    {
        using AudioPlayScene play = new AudioPlayScene(1.0f / 30.0f);
        AudioClip clip = AudioPlayScene.AddClip(1.0f);

        List<EntityHandle> entities = [];
        for (int i = 0; i < 4; i++)
        {
            EntityHandle entity = play.Scene.CreateEntity("emitter");
            play.Scene.SetLocalPosition(entity, new Float3(i * 10.0f, 0.0f, 0.0f));
            ref AudioSourceComponent component = ref play.Sources.Add(entity);
            component.Clip.SetDirect(clip);
            component.AutoPlay = true;
            component.Loop = true;
            component.Spatial = true;
            entities.Add(entity);
        }

        play.Start();

        List<VoiceHandle> voices = [];
        foreach (EntityHandle entity in entities)
        {
            Assert.True(play.Sources.Has(entity));
            ref readonly AudioSourceComponent component = ref play.Sources.Get(entity);
            Assert.True(component.Voice.IsValid);
            Assert.True(play.Engine.IsPlaying(component.Voice));
            voices.Add(component.Voice);
        }

        for (int i = 1; i < voices.Count; i++)
        {
            Assert.NotEqual(voices[0], voices[i]);
        }

        Assert.Equal(4, play.Engine.ActiveVoiceCount);
        play.Scene.Stop();
    }

    [Fact]
    public void AReverbSendFeedsTheSceneReverbFromThePlay()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(1.0f, 0.0f, 0.0f));
        play.Sources.Edit(entity).ReverbSend = 0.4f;
        play.Start();

        Assert.True(play.Sources.Has(entity));
        ref readonly AudioSourceComponent component = ref play.Sources.Get(entity);
        Assert.True(component.Voice.IsValid);
        Assert.True(play.Engine.GetVoiceStatus(component.Voice, out VoiceStatus status));
        Assert.True(Near(status.ReverbSend, 0.4f));

        play.Frame();
        Assert.True(play.Engine.IsPlaying(play.Sources.Get(entity).Voice));
        play.Scene.Stop();
    }

    [Fact]
    public void ABusNameRoutesTheVoiceOntoTheLayoutsCustomBus()
    {
        using AudioPlayScene play = new AudioPlayScene();

        AudioBusLayout layout = new AudioBusLayout();
        AudioNamedBus drums = new AudioNamedBus
        {
            Name = "drums",
            Parent = "Effects",
        };
        layout.CustomBuses.Add(drums);
        play.Engine.ApplyBusLayout(layout);

        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(0.0f, 0.0f, 0.0f));
        play.Sources.Edit(entity).BusName = "drums";
        play.Start();

        Assert.True(play.Sources.Has(entity));
        Assert.True(play.Sources.Get(entity).Voice.IsValid);
        Assert.True(play.Engine.GetVoiceStatus(play.Sources.Get(entity).Voice,
            out VoiceStatus status));
        Assert.True(status.BusName.Span.SequenceEqual("drums"));

        // A scene pause freezes a custom bus voice with the rest of the scene.
        play.Scene.SetSimulationEnabled(false);
        play.Frame();
        Assert.True(play.Engine.IsValidHandle(play.Sources.Get(entity).Voice));
        play.Scene.SetSimulationEnabled(true);
        play.Frame();
        Assert.True(play.Engine.IsPlaying(play.Sources.Get(entity).Voice));
        play.Scene.Stop();
    }

    /// A CUE on the source wins over the clip, and a repeated trigger varies: a two variant no
    /// repeat cue alternates, and the jitter lands inside the authored range.
    [Fact]
    public void ACueWinsOverTheClipAndVariesPerTrigger()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip fallback = AudioPlayScene.AddClip(0.2f);
        AudioClip stepA = AudioPlayScene.AddClip(0.2f);
        AudioClip stepB = AudioPlayScene.AddClip(0.2f);

        SoundCue cue = new SoundCue
        {
            PitchMin = 0.8f,
            PitchMax = 1.2f,
        };
        cue.Variants.Add(new SoundCueVariant(stepA, 1.0f));
        cue.Variants.Add(new SoundCueVariant(stepB, 1.0f));

        EntityHandle entity = play.AddSource(fallback, new Float3(0, 0, 0), false, false);
        {
            ref AudioSourceComponent component = ref play.Sources.Edit(entity);
            component.Cue.SetDirect(cue);
            component.SourceType = AudioSourceType.Cue;
        }

        play.Start();

        int previous = -1;
        for (int trigger = 0; trigger < 8; trigger++)
        {
            VoiceHandle voice = play.Audio.Play(entity);
            Assert.True(voice.IsValid);
            Assert.True(play.Engine.GetVoiceStatus(voice, out VoiceStatus status));
            Assert.True(status.Pitch >= 0.8f);
            Assert.True(status.Pitch <= 1.2f);

            int variant = play.Sources.Get(entity).LastCueVariant;
            if (previous >= 0)
            {
                Assert.NotEqual(previous, variant);
            }

            previous = variant;

            play.Engine.Stop(voice);
            for (int f = 0; f < 5; f++)
            {
                play.Frame();
            }
        }
    }

    /// The wet signal follows the LISTENER's occupancy, and the wettest zone containing it wins.
    [Fact]
    public void ReverbZonesFollowTheListener()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        _ = play.AddSource(clip, new Float3(0, 0, 0));

        EntityHandle listener = play.Scene.CreateEntity("ears");
        _ = play.Listeners.Add(listener);

        // One wide, gentle zone at the origin, and a tighter, wetter one overlapping it.
        EntityHandle hall = play.Scene.CreateEntity("hall");
        ref AudioReverbZoneComponent hallZone = ref play.Zones.Add(hall);
        hallZone.Radius = 10.0f;
        hallZone.WetLevel = 0.5f;
        hallZone.EdgeFade = 0.5f;

        EntityHandle cave = play.Scene.CreateEntity("cave");
        ref AudioReverbZoneComponent caveZone = ref play.Zones.Add(cave);
        caveZone.Radius = 4.0f;
        caveZone.WetLevel = 0.9f;
        caveZone.EdgeFade = 0.25f;

        play.Start();
        play.Frame();

        ulong group = play.Audio.SceneGroup;
        Assert.NotEqual(0ul, group);

        // Deep inside both: the wetter wins, at full blend.
        Assert.True(Near(play.Engine.SceneReverbWet(group), 0.9f, 0.02f));

        // Outside the tighter one but inside the wide one's edge band: partial.
        play.Scene.SetLocalPosition(listener, new Float3(8.0f, 0.0f, 0.0f));
        play.Scene.UpdateTransforms();
        play.Frame();
        float edgeWet = play.Engine.SceneReverbWet(group);
        Assert.True(edgeWet > 0.0f);
        Assert.True(edgeWet < 0.45f);

        // Far outside every zone: dry.
        play.Scene.SetLocalPosition(listener, new Float3(50.0f, 0.0f, 0.0f));
        play.Scene.UpdateTransforms();
        play.Frame();
        Assert.True(Near(play.Engine.SceneReverbWet(group), 0.0f));
    }

    /// EVERY active listener collects, which is what a split screen's ears are, and the first stays
    /// the primary.
    [Fact]
    public void EveryActiveListenerCollectsAndTheFirstIsPrimary()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(0.5f);
        _ = play.AddSource(clip, new Float3(0, 0, 0));

        EntityHandle first = play.Scene.CreateEntity("p1");
        play.Scene.SetLocalPosition(first, new Float3(-5.0f, 0.0f, 0.0f));
        _ = play.Listeners.Add(first);

        EntityHandle second = play.Scene.CreateEntity("p2");
        play.Scene.SetLocalPosition(second, new Float3(5.0f, 0.0f, 0.0f));
        _ = play.Listeners.Add(second);

        // Inactive, so it is never collected.
        EntityHandle spectator = play.Scene.CreateEntity("spectator");
        play.Listeners.Add(spectator).IsActive = false;

        play.Start();
        play.Scene.UpdateTransforms();
        play.Frame();

        ReadOnlySpan<ListenerPose> poses = play.Audio.ListenerPoses;
        Assert.Equal(2, poses.Length);
        Assert.True(Near(poses[0].Position.X, -5.0f));
        Assert.True(Near(poses[1].Position.X, 5.0f));
        Assert.True(Near(play.Audio.ListenerPosition.X, -5.0f));
    }

    /// An entity that starts inactive is SILENT; deactivating stops the voice rather than skipping
    /// an update, and reactivating restarts an automatic source.
    [Fact]
    public void TheEntityActiveEdgesStartAndStopTheVoice()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(1.0f, 0.0f, 0.0f));

        // BEFORE the start, which is the scene starts inactive case.
        play.Scene.SetActive(entity, false);
        play.Start();

        Assert.True(play.Sources.Has(entity));

        // Automatic playback started nothing.
        Assert.False(play.Sources.Get(entity).Voice.IsValid);
        play.Frame();
        Assert.False(play.Sources.Get(entity).Voice.IsValid);

        // The activation edge starts it now.
        play.Scene.SetActive(entity, true);
        play.Frame();
        Assert.True(play.Sources.Get(entity).Voice.IsValid);
        Assert.True(play.Engine.IsPlaying(play.Sources.Get(entity).Voice));

        // The deactivation edge STOPS it, which is silence rather than a skipped update.
        VoiceHandle live = play.Sources.Get(entity).Voice;
        play.Scene.SetActive(entity, false);
        play.Frame();
        Assert.False(play.Sources.Get(entity).Voice.IsValid);
        Assert.False(play.Engine.IsValidHandle(live));

        // And it comes back, being a looping automatic source.
        play.Scene.SetActive(entity, true);
        play.Frame();
        Assert.True(play.Sources.Get(entity).Voice.IsValid);
        Assert.True(play.Engine.IsPlaying(play.Sources.Get(entity).Voice));
    }

    /// SetClip lands the identity and drops the direct object; a playing voice runs on. With no
    /// resolve behind the scene there is no manager, so nothing binds until one comes.
    [Fact]
    public void SetClipSwapsTheIdentityAndLeavesThePlayingVoiceAlone()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(0, 0, 0));
        play.Start();
        Assert.True(play.Audio.IsPlaying(entity));

        Guid id = Guid.NewGuid();
        play.Audio.SetClip(entity, id);
        Assert.Equal(id, play.Sources.Get(entity).Clip.Id);
        Assert.True(play.Sources.Get(entity).Clip.Get == null, "the direct override is gone");
        Assert.Null(play.Sources.Resources);
        Assert.True(play.Audio.IsPlaying(entity), "the voice already started keeps going");

        // No source: a no-op.
        play.Audio.SetClip(play.Scene.CreateEntity("bare"), id);
    }

    /// A stolen voice read as a finished one shot: the handle was reaped and the source stayed
    /// silent for the rest of the scene.
    [Fact]
    public void ALoopingAutoPlaySourceTakenForAnotherVoiceComesBackWhenOneIsFree()
    {
        using AudioPlayScene play = new AudioPlayScene();
        AudioClip clip = AudioPlayScene.AddClip(1.0f);
        EntityHandle entity = play.AddSource(clip, new Float3(0, 0, 0));
        play.Start();
        play.Frame();
        Assert.True(play.Engine.IsValidHandle(play.Sources.Get(entity).Voice));

        // Fill the pool with louder business: the source's voice is the one taken.
        List<VoiceHandle> loud = [];
        AudioPlayParams high = new AudioPlayParams
        {
            Loop = true,
            Priority = 250,
        };
        for (uint i = 0; i < play.Settings.VoiceCount; i++)
        {
            loud.Add(play.Engine.Play(clip, high));
        }

        play.Frame();
        Assert.False(play.Engine.IsValidHandle(play.Sources.Get(entity).Voice), "taken");

        // While the pool stays full it waits, taking nothing.
        play.Frame();
        Assert.True(play.Sources.Get(entity).AwaitingVoice, "waiting for a voice");
        foreach (VoiceHandle voice in loud)
        {
            Assert.True(play.Engine.IsValidHandle(voice), "took no other's");
        }

        // A voice frees: the source plays again.
        play.Engine.Stop(loud[0]);
        for (int i = 0; i < 10; i++)
        {
            play.Frame(0.05f);
        }

        Assert.True(play.Engine.IsPlaying(play.Sources.Get(entity).Voice), "back");
        Assert.False(play.Sources.Get(entity).AwaitingVoice);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        AudioPlayScene.Near(a, b, epsilon);
}
