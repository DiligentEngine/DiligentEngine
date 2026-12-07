using System.Collections.Generic;

namespace Diligent.Audio;

/// The whole layout: the fixed buses' tuning, and any named ones on top.
public sealed class AudioBusLayout
{
    private readonly AudioBusSettings[] m_buses =
        [new AudioBusSettings(), new AudioBusSettings(), new AudioBusSettings(),
         new AudioBusSettings()];

    public IReadOnlyList<AudioBusSettings> Buses => m_buses;

    public List<AudioNamedBus> CustomBuses { get; } = [];

    public AudioBusSettings this[AudioBus bus] => m_buses[(int)bus];
}
