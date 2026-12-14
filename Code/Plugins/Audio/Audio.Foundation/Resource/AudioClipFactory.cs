using System;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Resource;

namespace Diligent.Audio.Resource;

/// Builds a cooked record into a playable clip.
///
/// PURELY CPU either way: an in memory clip reads its container bytes, and a streamed one takes a
/// lazy source that pages them on demand. Nothing is uploaded, so the whole build runs on a worker
/// and there is nothing left for the main thread to do.
public sealed class AudioClipFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<AudioClip>();

    public Type CookedType => typeof(AudioClipSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// The Beef deleted the record it read on both arms; here it is the collector's, so something
    /// else stored under this type name is simply a failed pattern match.
    private static AudioClip? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not AudioClipSource source)
        {
            return null;
        }

        AudioClip clip = new AudioClip
        {
            Channels = source.Channels,
            SampleRate = source.SampleRate,
            FrameCount = source.FrameCount,
            DurationSeconds = source.DurationSeconds,
            Gain = source.Gain,
            Loop = source.Loop,
            LoopStartFrame = source.LoopStartFrame,
            LoopEndFrame = source.LoopEndFrame,
            Stream = source.Stream,
            KeepCompressed = source.KeepCompressed,
        };

        if (source.Stream)
        {
            clip.StreamSource = new ContentInstanceStreamSource(instance);
            return clip;
        }

        IStream? data = instance.ReadData("data");
        if (data is null)
        {
            // A clip with no payload is not playable, and answering one would put a silent voice
            // in the pool for every play of it.
            clip.Dispose();
            return null;
        }

        try
        {
            long size = data.Size();
            if (size <= 0)
            {
                clip.Dispose();
                return null;
            }

            CollectionsMarshal.SetCount(clip.EncodedData, (int)size);
            if (data.Read(CollectionsMarshal.AsSpan(clip.EncodedData)) != (int)size)
            {
                clip.Dispose();
                return null;
            }

            return clip;
        }
        finally
        {
            (data as IDisposable)?.Dispose();
        }
    }
}
