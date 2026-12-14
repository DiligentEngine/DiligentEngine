using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Audio.Resource;

/// The cooked WIRE for a cue: the variants as PARALLEL ARRAYS of clip id and weight.
///
/// A variant points at its clip by ID rather than carrying it, so one clip backs as many cues as
/// reference it and the edge is what a reload of that clip travels along.
[Serialized(1)]
public sealed partial class SoundCueSource
{
    public List<Guid> ClipId = [];
    public List<float> Weight = [];

    /// The pick mode, as its ordinal.
    public byte Mode;

    public float PitchMin = 1.0f;
    public float PitchMax = 1.0f;
    public float VolumeMin = 1.0f;
    public float VolumeMax = 1.0f;
}
