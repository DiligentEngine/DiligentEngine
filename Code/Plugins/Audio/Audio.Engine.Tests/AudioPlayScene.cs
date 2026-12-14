using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Audio.Tests;

/// A headless engine and a scene wired to it: what every audio scene case is built from.
///
/// A HEADLESS engine opens no device, so the update pumps the mixer itself and the whole voice state
/// machine runs deterministically here and on a machine with no sound card.
internal sealed class AudioPlayScene : IDisposable
{
    /// The merge window is NOUGHT by default, because these cases place explicit voices and the
    /// window would collapse them. A case about merging sets its own.
    public AudioPlayScene(float dedupeWindowSeconds = 0.0f)
    {
        Settings.Headless = true;
        Settings.DedupeWindowSeconds = dedupeWindowSeconds;
        Engine = new AudioEngine(Settings);

        AudioScene.AddAudioSceneManagers(Scene);
        Audio = Scene.GetSystem<AudioSceneSystem>()!;
        Audio.SetEngine(Engine);
    }

    public AudioEngineSettings Settings { get; } = new AudioEngineSettings();

    public AudioEngine Engine { get; }

    public Scene Scene { get; } = new Scene("audio-test");

    /// BORROWED from the scene.
    public AudioSceneSystem Audio { get; }

    public AudioSourceComponentManager Sources =>
        Scene.GetSystem<AudioSourceComponentManager>()!;

    public AudioListenerComponentManager Listeners =>
        Scene.GetSystem<AudioListenerComponentManager>()!;

    public AudioReverbZoneComponentManager Zones =>
        Scene.GetSystem<AudioReverbZoneComponentManager>()!;

    /// A sine encoded as a real wav, so the engine decodes and registers it exactly as it would a
    /// cooked clip.
    public static AudioClip MakeToneClip(float seconds, uint sampleRate = 8000, uint channels = 1)
    {
        List<short> samples = [];
        int frameCount = (int)(seconds * sampleRate);
        for (int frame = 0; frame < frameCount; frame++)
        {
            float t = (float)frame / sampleRate;
            short sample = (short)(0.5f * Sin(2.0f * 3.14159265f * 440.0f * t) * 32000.0f);
            for (uint channel = 0; channel < channels; channel++)
            {
                samples.Add(sample);
            }
        }

        AudioClip clip = new AudioClip();
        Assert.True(AudioCodec.EncodeWav(CollectionsMarshal.AsSpan(samples), channels, sampleRate,
            clip.EncodedData));
        Assert.True(AudioCodec.Probe(clip.EncodedBytes, out AudioClipMetadata metadata));

        clip.Channels = metadata.Channels;
        clip.SampleRate = metadata.SampleRate;
        clip.FrameCount = metadata.FrameCount;
        clip.DurationSeconds = metadata.DurationSeconds;
        return clip;
    }

    public static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// A tone clip for a case to place. The Beef fixture OWNED the clips it made and freed them;
    /// the collector owns them here, so this is static and the fixture keeps no list.
    public static AudioClip AddClip(float seconds, uint sampleRate = 8000,
        uint channels = 1) => MakeToneClip(seconds, sampleRate, channels);

    public EntityHandle AddSource(AudioClip clip, Float3 position, bool autoPlay = true,
        bool loop = true)
    {
        EntityHandle entity = Scene.CreateEntity("source");
        Scene.SetLocalPosition(entity, position);

        ref AudioSourceComponent component = ref Sources.Add(entity);
        component.Clip.SetDirect(clip);
        component.AutoPlay = autoPlay;
        component.Loop = loop;
        return entity;
    }

    public void Start()
    {
        Scene.Start();
        Scene.SetSimulationEnabled(true);
    }

    public void Frame(float deltaTime = 1.0f / 60.0f)
    {
        Scene.Update(deltaTime);
        Engine.Update(deltaTime);
    }

    public void Dispose()
    {
        Scene.Dispose();
        Engine.Dispose();
    }
}
