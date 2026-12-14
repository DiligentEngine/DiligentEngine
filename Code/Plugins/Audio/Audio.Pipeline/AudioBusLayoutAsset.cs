using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Audio.Pipeline;

/// The mixer, as the inspector edits it.
[DisplayName("Audio Bus Layout")]
[Serialized]
public sealed partial class AudioBusLayoutAsset : Asset
{
    /// How many custom buses an author can add.
    public const int CustomBusSlotCount = 8;

    public AudioBusAuthoring Master = new AudioBusAuthoring();
    public AudioBusAuthoring Effects = new AudioBusAuthoring();
    public AudioBusAuthoring Music = new AudioBusAuthoring();
    public AudioBusAuthoring UI = new AudioBusAuthoring();

    public List<AudioCustomBusSlot> Custom = [];

    public AudioBusLayoutAsset()
    {
        for (int i = 0; i < CustomBusSlotCount; i++)
        {
            Custom.Add(new AudioCustomBusSlot());
        }
    }
}
