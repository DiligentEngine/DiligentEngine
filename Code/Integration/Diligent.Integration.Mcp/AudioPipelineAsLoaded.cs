using Diligent.Audio.Pipeline;
using Diligent.Audio.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Integration.Mcp;

/// What loading the audio plugin's Pipeline part adds, for the tests that build their own pipeline
/// registries with no plugin host: its asset and product types, its builders, the sound file
/// importer and its creators.
internal static class AudioPipelineAsLoaded
{
    public static void AddTo(BuilderRegistry? builders, ImporterRegistry? importers,
        AssetCreatorRegistry? creators)
    {
        AudioPipeline.RegisterAll();
        AudioResources.RegisterAll();
        PipelinePluginServices services =
            new PipelinePluginServices(new PipelineRegistries(builders, importers, creators));
        AudioPipelinePart.AddTo(services);
    }
}
