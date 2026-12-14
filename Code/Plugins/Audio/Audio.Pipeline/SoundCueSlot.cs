using System;
using Diligent.Core.Serialization;

namespace Diligent.Audio.Pipeline;

/// One weighted variant of a cue.
[Serialized]
public sealed partial class SoundCueSlot
{
    /// Empty means the slot is unused.
    public Guid ClipId = Guid.Empty;

    public float Weight = 1.0f;
}
