using Diligent.Audio.Resource;
using Diligent.Engine.Domain;

namespace Diligent.Engine.Audio;

/// The audio domain the plugin adds to the engine composition: the resource libraries it brings
/// (the clip's, the cue's and the bus layout's factories, and the sound sequence track) and the
/// catalog that describes its types. Its scene managers come through the plugin's scene
/// contributions. Built on first use, so no static initialisation order matters.
public static class AudioDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("audio", null,
        [
            AudioResources.Module,
            AudioSequenceTracks.Module,
        ],
        AudioReflection.RegisterAll);
}
