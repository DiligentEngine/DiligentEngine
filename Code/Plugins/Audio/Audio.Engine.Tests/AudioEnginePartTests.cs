using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AudioMiniaudio;
using Diligent.Audio;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// The audio plugins' Engine parts: what a project that enables them gets, what audio refuses
/// without a backend, and what leaves with them.
///
/// THE PARTS ARE REGISTERED BY NAME: a C# part registers as its assembly loads (PluginRegistry),
/// and nothing here touches the miniaudio plugin's assembly before the host is made.
[Collection("EngineAudio")]
public sealed class AudioEnginePartTests
{
    /// A backend registered before miniaudio's plugin loads, so the plugin's choosing miniaudio is
    /// seen.
    private sealed class EarlierBackend : IAudioBackend
    {
        public string Id => "earlier";

        public AudioFeatures Features => new AudioFeatures();

        public IAudioOutput? CreateOutput(AudioOutputSettings settings) => null;
    }

    private static void LinkParts()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(AudioEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(AudioMiniaudioEnginePart).Module.ModuleHandle);
    }

    private static bool HasModule(string id)
    {
        foreach (DomainModule module in EngineComposition.Modules)
        {
            if (module.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// Audio needs a provider of audio.backend: alone, it is refused saying so and adds nothing.
    [Fact]
    public void AudioAloneIsRefusedForWantOfABackend()
    {
        LinkParts();

        // As a host starts: no backend until a plugin brings one.
        _ = MiniaudioAudioBackend.Unregister();
        try
        {
            SubsystemManager subsystems = new SubsystemManager();
            EnginePluginServices services = new EnginePluginServices();
            PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            Assert.True(services.Attach(host));
            Assert.True(host.AddRegistered().IsOk);
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["audio"], report);
            Assert.Empty(report.Loaded);
            PluginRefusal? refusal = report.FindRefusal("audio");
            Assert.NotNull(refusal);
            Assert.Contains("needs a provider of 'audio.backend', and none is enabled",
                refusal.Reason, StringComparison.Ordinal);
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(AudioSourceComponentManager)));
            Assert.False(subsystems.HasSubsystem<AudioSubsystem>());
            host.Unload();
        }
        finally
        {
            MiniaudioAudioBackend.Register();
        }
    }

    /// Loaded, miniaudio first: the backend registered and active, the source, listener, reverb zone
    /// and scene managers added to scenes, the audio domain, the subsystem with the project's bus
    /// layout from the plugin's settings. Unloaded, all of it goes, the backend with it.
    [Fact]
    public void TheBackendLoadsFirstAndAudioAddsItsManagersDomainAndSubsystem()
    {
        LinkParts();
        _ = MiniaudioAudioBackend.Unregister();
        AudioBackends.Register(new EarlierBackend());
        try
        {
            SubsystemManager subsystems = new SubsystemManager();
            EnginePluginServices services = new EnginePluginServices();
            PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            Assert.True(services.Attach(host));
            Assert.True(host.AddRegistered().IsOk);
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(AudioSourceComponentManager)), "the engine adds none of its own");
            Assert.False(HasModule("audio"));

            Guid layout = Guid.Parse("6b1e9c3d-2f4a-4c5b-8d7e-1a2b3c4d5e6f");

            // Listed dependent first.
            EnabledPlugin audio = new EnabledPlugin { Id = "audio" };
            AudioSettings settings = new AudioSettings { DefaultBusLayoutId = layout };
            Assert.True(EnabledPlugin.WriteSettings(settings, audio.Settings).IsOk);
            List<EnabledPlugin> entries = [audio, new EnabledPlugin { Id = "audio_miniaudio" }];

            PluginLoadReport report = new PluginLoadReport();
            host.Load(entries, report);
            Assert.Empty(report.Refused);
            Assert.Equal(2, report.Loaded.Count);
            Assert.Equal("audio_miniaudio", report.Loaded[0]);
            Assert.Equal("audio", report.Loaded[1]);
            Assert.NotNull(AudioBackends.Active);

            // The plugin's backend is the active one.
            Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active.Id);
            foreach (Type type in (Type[])[typeof(AudioSourceComponentManager),
                typeof(AudioListenerComponentManager), typeof(AudioReverbZoneComponentManager),
                typeof(AudioSceneSystem)])
            {
                Assert.True(SceneModuleContributions.Global.Contains(type));
            }

            Assert.True(HasModule("audio"));
            AudioSubsystem? added = subsystems.GetSubsystem<AudioSubsystem>();
            Assert.NotNull(added);

            // The plugin's setting, applied as a run starts.
            Assert.Equal(layout, added.DefaultBusLayout);
            using (Scene scene = new Scene("audio-plugin"))
            {
                SceneModuleContributions.Global.InstallAll(scene);
                Assert.True(scene.HasSystem<AudioSourceComponentManager>());
                Assert.True(scene.HasSystem<AudioSceneSystem>());
            }

            host.Unload();
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(AudioSourceComponentManager)));
            Assert.False(SceneModuleContributions.Global.Contains(typeof(AudioSceneSystem)));
            Assert.False(HasModule("audio"));
            Assert.False(subsystems.HasSubsystem<AudioSubsystem>());

            // The backend left with its plugin.
            Assert.Null(AudioBackends.Find(MiniaudioAudioBackend.Id));
        }
        finally
        {
            _ = AudioBackends.Unregister("earlier");
            MiniaudioAudioBackend.Register();
        }
    }
}
