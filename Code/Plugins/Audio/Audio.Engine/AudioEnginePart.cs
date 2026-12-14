using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Audio;
using Diligent.Audio.Resource;
using Diligent.Engine.Composition;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Audio;

/// Audio.Engine: the Engine part of the engine's official audio package, loaded by every host whose
/// project enables it. Its load registers the cooked clip's, cue's and bus layout's types in every
/// host (a cook reads them as a player does) and, where the engine offers its service, adds the
/// audio managers and scene system to every scene, live ones included, and the audio domain (the
/// resources' factories and the sound sequence track). Every host gets the AudioSubsystem, which
/// plays through the active backend, a backend plugin's, loaded first (audio depends on the
/// audio.backend slot), and applies the project's bus layout (the plugin's settings) when a run
/// starts. What it adds through the service is recorded and taken out when the plugin unloads;
/// Unload takes the subsystem back, which the recording does not hold.
///
/// THE SCRIPT SURFACE IS GONE with the scripting: the Beef also put `Audio` and `scene.Audio` with
/// the components on the process's script surfaces while the plugin was enabled.
public sealed class AudioEnginePart : PluginPart
{
    public const string PluginIdentifier = "audio";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Audio.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    // The managers AudioScene.AddAudioSceneManagers installs, one contribution each and in its
    // order, so each is taken out of the scenes by its own type.
    private static void InstallSources(Scene scene) =>
        _ = scene.AddSystem<AudioSourceComponentManager>();

    private static void InstallListeners(Scene scene) =>
        _ = scene.AddSystem<AudioListenerComponentManager>();

    private static void InstallReverbZones(Scene scene) =>
        _ = scene.AddSystem<AudioReverbZoneComponentManager>();

    private static void InstallScene(Scene scene) => _ = scene.AddSystem<AudioSceneSystem>();

    private static void AddManager<T>(string id, Action<Scene> install) =>
        EnginePluginServices.AddSceneManager(new SceneModuleContribution
        {
            Id = id,
            Install = install,
            SystemType = typeof(T),
        });

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioResources.RegisterAll();
        AudioSettings? settings = context.Settings<AudioSettings>();
        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine != null)
        {
            // The managers go in STATICALLY, which the composition's own row records: the
            // contributions are global, so the service a part found is what says the host offers
            // one at all.
            AddManager<AudioSourceComponentManager>("audio.sources", InstallSources);
            AddManager<AudioListenerComponentManager>("audio.listeners", InstallListeners);
            AddManager<AudioReverbZoneComponentManager>("audio.reverb_zones", InstallReverbZones);
            AddManager<AudioSceneSystem>("audio.scene", InstallScene);
            _ = engine.AddDomain(AudioDomain.Module);
        }

        AudioSubsystem? audio = context.Subsystems?.AddSubsystem<AudioSubsystem>();
        if ((audio != null) && (settings != null))
        {
            audio.SetDefaultBusLayout(settings.DefaultBusLayoutId);
        }
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Subsystems?.RemoveSubsystem<AudioSubsystem>();
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new AudioEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(AudioEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
