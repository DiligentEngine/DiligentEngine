using System;
using Diligent.Content;
using Diligent.Resource;

using static Diligent.Core.Math;

namespace Diligent.Audio.Resource;

/// Builds a cooked cue, binding each variant's clip through the manager.
///
/// SYNCHRONOUS ONLY: the binds are what record the cue to clip edges, and an edge belongs to the
/// manager, written on the thread that owns it. A clip binds asynchronously on its own.
public sealed class SoundCueFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SoundCue>();

    public Type CookedType => typeof(SoundCueSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not SoundCueSource source)
        {
            return null;
        }

        SoundCue cue = new SoundCue
        {
            Mode = (SoundCueMode)source.Mode,
            PitchMin = source.PitchMin,
            PitchMax = source.PitchMax,
            VolumeMin = source.VolumeMin,
            VolumeMax = source.VolumeMax,
        };

        int count = Min(source.ClipId.Count, source.Weight.Count);
        for (int i = 0; i < count; i++)
        {
            SoundCueVariant variant = new SoundCueVariant { Weight = source.Weight[i] };

            // A nil id is an empty slot, which resolving skips: an authored gap in a cue is not an
            // error.
            if (source.ClipId[i] != Guid.Empty)
            {
                // The bind is what records the cue to clip edge, so this is not merely a lookup:
                // it is how a reimported clip reaches every cue playing it. A clip still decoding
                // leaves the slot empty rather than stalling the cue.
                Proxy<AudioClip> clip = manager.Bind<AudioClip>(source.ClipId[i]);
                variant.Clip = clip.Get;
            }

            cue.Variants.Add(variant);
        }

        return cue;
    }
}
