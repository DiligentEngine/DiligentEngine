using System;
using Diligent.Pipeline.Core;

namespace Diligent.Audio.Pipeline;

/// The audio domain's New Asset creators: a bus layout and a sound cue at their defaults.
public static class AudioCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Audio Bus Layout", "Audio",
            typeof(AudioBusLayoutAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("BusLayout"),
                typeof(AudioBusLayoutAsset), new AudioBusLayoutAsset())));
        _ = registry.Register(new AssetCreator("Sound Cue", "Audio", typeof(SoundCueAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("SoundCue"),
                typeof(SoundCueAsset), new SoundCueAsset())));
    }
}
