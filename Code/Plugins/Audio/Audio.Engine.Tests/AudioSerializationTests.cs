using System;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// What of an audio component reaches disk, and what stays behind.
[Collection("EngineAudio")]
public sealed class AudioSerializationTests
{
    /// The AUTHORED fields round trip; the runtime voice handle does not.
    [Fact]
    public void ComponentsRoundTripThroughTheScene()
    {
        Guid clipId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        Guid cueId = new Guid(11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);

        using Scene source = new Scene("level");
        _ = source.AddSystem<AudioSourceComponentManager>();
        _ = source.AddSystem<AudioListenerComponentManager>();

        EntityHandle emitter = source.CreateEntity("emitter");
        {
            ref AudioSourceComponent authored =
                ref source.GetSystem<AudioSourceComponentManager>()!.Add(emitter);
            authored.Clip.SetId(clipId);
            authored.Cue.SetId(cueId);

            // The discriminant has to survive as well.
            authored.SourceType = AudioSourceType.Cue;
            authored.Bus = AudioBus.Music;
            authored.BusName = "drums";
            authored.ReverbSend = 0.35f;
            authored.Volume = 0.7f;
            authored.Pitch = 1.25f;
            authored.Loop = true;
            authored.Spatial = true;
            authored.AutoPlay = true;
            authored.Priority = 200;
            authored.MinDistance = 2.5f;
            authored.MaxDistance = 80.0f;
            authored.AttenuationModel = AudioAttenuationModel.Linear;
            authored.Rolloff = 1.5f;
            authored.DopplerFactor = 0.5f;
            authored.ConeInnerAngleDegrees = 45.0f;
            authored.ConeOuterAngleDegrees = 90.0f;
            authored.ConeOuterGain = 0.25f;

            // Runtime state that must NOT travel.
            authored.Voice = new VoiceHandle(7, 3);
        }

        EntityHandle ears = source.CreateEntity("ears");
        source.GetSystem<AudioListenerComponentManager>()!.Add(ears).IsActive = false;

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<AudioSourceComponentManager>();
        _ = loaded.AddSystem<AudioListenerComponentManager>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        EntityHandle loadedEmitter = loaded.FindEntity(source.GetEntityId(emitter));
        Assert.True(loadedEmitter.IsAssigned);
        AudioSourceComponentManager loadedSources =
            loaded.GetSystem<AudioSourceComponentManager>()!;
        Assert.True(loadedSources.Has(loadedEmitter));
        ref readonly AudioSourceComponent reloaded = ref loadedSources.Get(loadedEmitter);

        Assert.Equal(clipId, reloaded.Clip.Id);
        Assert.Equal(cueId, reloaded.Cue.Id);
        Assert.Equal(AudioSourceType.Cue, reloaded.SourceType);
        Assert.Equal(AudioBus.Music, reloaded.Bus);
        Assert.Equal("drums", reloaded.BusName);
        Assert.True(Near(reloaded.ReverbSend, 0.35f));
        Assert.True(Near(reloaded.Volume, 0.7f));
        Assert.True(Near(reloaded.Pitch, 1.25f));
        Assert.True(reloaded.Loop);
        Assert.True(reloaded.Spatial);
        Assert.True(reloaded.AutoPlay);
        Assert.Equal(200, reloaded.Priority);
        Assert.True(Near(reloaded.MinDistance, 2.5f));
        Assert.True(Near(reloaded.MaxDistance, 80.0f));
        Assert.Equal(AudioAttenuationModel.Linear, reloaded.AttenuationModel);
        Assert.True(Near(reloaded.Rolloff, 1.5f));
        Assert.True(Near(reloaded.DopplerFactor, 0.5f));
        Assert.True(Near(reloaded.ConeInnerAngleDegrees, 45.0f));
        Assert.True(Near(reloaded.ConeOuterAngleDegrees, 90.0f));
        Assert.True(Near(reloaded.ConeOuterGain, 0.25f));

        // The runtime handle did not travel.
        Assert.False(reloaded.Voice.IsValid);

        EntityHandle loadedEars = loaded.FindEntity(source.GetEntityId(ears));
        Assert.True(loadedEars.IsAssigned);
        AudioListenerComponentManager loadedListeners =
            loaded.GetSystem<AudioListenerComponentManager>()!;
        Assert.True(loadedListeners.Has(loadedEars));
        Assert.False(loadedListeners.Get(loadedEars).IsActive);
    }

    /// The user's mixer state captures off one engine, survives a store round trip, and reproduces
    /// the mixer on a fresh one.
    [Fact]
    public void UserVolumesCaptureStoreAndApply()
    {
        // The store loads THROUGH the registry, so the section has to be in it or the reload finds
        // bytes it cannot name.
        AudioEngineSerializables.RegisterAll();

        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
        };

        using AudioEngine engine = new AudioEngine(settings);
        engine.SetBusVolume(AudioBus.Music, 0.25f);
        engine.SetBusMuted(AudioBus.Effects, true);

        Settings.Settings store = new Settings.Settings();
        store.Section<AudioUserSettings>().CaptureFrom(engine);

        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer,
            (stream, mode) => new BinarySerializerContext(stream, mode)).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        Settings.Settings loaded = new Settings.Settings();
        Assert.True(loaded.Load(buffer,
            (stream, mode) => new BinarySerializerContext(stream, mode)).IsOk);

        AudioUserSettings? user = loaded.Find<AudioUserSettings>();
        Assert.NotNull(user);
        Assert.True(Near(user.Volumes[(int)AudioBus.Music], 0.25f));
        Assert.True(user.Muted[(int)AudioBus.Effects]);

        using AudioEngine fresh = new AudioEngine(settings);
        user.ApplyTo(fresh);
        Assert.True(Near(fresh.BusVolume(AudioBus.Music), 0.25f));
        Assert.True(fresh.BusMuted(AudioBus.Effects));
        Assert.True(Near(fresh.BusVolume(AudioBus.Master), 1.0f));
    }

    /// The engine honours its configured slot count and ignores an index past it.
    [Fact]
    public void ListenerSlotsHonourTheConfiguredCount()
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            ListenerCount = 3,
        };

        using AudioEngine engine = new AudioEngine(settings);
        Assert.Equal(3u, engine.ListenerCount);

        engine.SetListenerTransformIndexed(2, new Float3(1, 2, 3), new Float3(0, 0, -1),
            new Float3(0, 1, 0), new Float3(0, 0, 0));

        // Out of bounds: it does nothing rather than writing past the slots.
        engine.SetListenerTransformIndexed(7, new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0), new Float3(0, 0, 0));
        engine.SetListenerEnabled(1, false);

        // The pump survives a partial configuration.
        engine.Update(1.0f / 60.0f);
    }

    private static bool Near(float a, float b) => AudioPlayScene.Near(a, b);
}
