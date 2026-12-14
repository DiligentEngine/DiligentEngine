using System;
using Diligent.Content;
using Diligent.Resource;

namespace Diligent.Audio.Resource;

/// Builds a cooked mixer layout into the product an engine applies.
///
/// PURELY CPU: a layout is data, with nothing to upload.
public sealed class AudioBusLayoutFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<AudioBusLayoutResource>();

    public Type CookedType => typeof(AudioBusLayoutSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static AudioBusLayoutResource? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not AudioBusLayoutSource source)
        {
            return null;
        }

        AudioBusLayoutResource resource = new AudioBusLayoutResource();
        source.FillLayout(resource.Layout);
        return resource;
    }
}
