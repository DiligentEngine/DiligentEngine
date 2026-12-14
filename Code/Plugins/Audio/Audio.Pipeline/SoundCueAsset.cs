using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Audio.Pipeline;

/// Weighted clip variants with a little randomisation, so a repeated sound is not identical every
/// time.
///
/// A FIXED bank of slots rather than a list, so the generic property page edits it without an array
/// editor.
[DisplayName("Sound Cue")]
[Serialized]
public sealed partial class SoundCueAsset : Asset
{
    public const int SlotCount = 8;

    public List<SoundCueSlot> Slots = [];

    public byte Mode;
    public float PitchMin = 1.0f;
    public float PitchMax = 1.0f;
    public float VolumeMin = 1.0f;
    public float VolumeMax = 1.0f;

    public SoundCueAsset()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            Slots.Add(new SoundCueSlot());
        }
    }
}
