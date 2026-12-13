using Diligent.Audio.Resource;
using Diligent.Engine.Domain;

namespace Diligent.Engine.Audio;

/// The audio domain's declaration for the engine composition: its scene content, the resource
/// libraries it brings, and the catalog that describes its types. Built on first use, so no static
/// initialisation order matters.
public static class AudioDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule(
        "audio",
        AudioScene.AddAudioSceneManagers,
        [
            AudioResources.Module,
            AudioSequenceTracks.Module,
        ],
        AudioReflection.RegisterAll);
}
