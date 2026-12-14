using System;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Audio.Resource;

/// Registration for the audio resource types.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else. Without the registration an instance writes its
/// primary fine and reads it back as null, which looks like a missing asset rather than a missing
/// call.
[SerializableRegistry]
public static partial class AudioResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters. The factories belong here, with the resources they produce, not with an engine
    /// subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("audio",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<AudioClip, AudioClipSource, AudioClipFactory>(),
            ResourceFactoryDesc.ByDefault<AudioBusLayoutResource, AudioBusLayoutSource,
                AudioBusLayoutFactory>(),
            ResourceFactoryDesc.ByDefault<SoundCue, SoundCueSource, SoundCueFactory>(),
        ]);

    /// The manager does not take ownership, so the caller keeps the factories alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, AudioClipFactory clips,
        AudioBusLayoutFactory layouts, SoundCueFactory cues)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.AddFactory(clips);
        manager.AddFactory(layouts);
        manager.AddFactory(cues);
    }
}
