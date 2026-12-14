using System;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Audio.Pipeline;

/// The audio plugin's New Asset creators: a bus layout and a sound cue at their defaults.
public static class AudioCreators
{
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(new AssetCreator("Audio Bus Layout", "Audio",
            typeof(AudioBusLayoutAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("BusLayout"),
                typeof(AudioBusLayoutAsset), new AudioBusLayoutAsset())));
        _ = services.AddCreator(new AssetCreator("Sound Cue", "Audio", typeof(SoundCueAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("SoundCue"),
                typeof(SoundCueAsset), new SoundCueAsset())));
    }
}
