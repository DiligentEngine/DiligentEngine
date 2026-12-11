using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Audio;

/// A sphere of environmental reverb, which follows the LISTENER rather than any source.
///
/// While the scene's listener is inside, the scene's effects tier reverberates: the wet signal
/// fades in across the edge band, and the WETTEST zone containing the listener wins.
[SerializableComponent("audio.ReverbZone")]
[DisplayName("Reverb Zone")]
[Category("Audio")]
[Description("Adds reverb to the scene's sound while the listener is inside its sphere.")]
public struct AudioReverbZoneComponent : ISerializable
{
    public float Radius = 8.0f;

    /// The fraction of the radius over which the wet signal fades from nothing to full.
    public float EdgeFade = 0.25f;

    public float RoomSize = 0.6f;
    public float Damping = 0.4f;
    public float WetLevel = 0.5f;
    public bool Enabled = true;

    public AudioReverbZoneComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "edgeFade", ref EdgeFade);
        SerializeValue(ar, "roomSize", ref RoomSize);
        SerializeValue(ar, "damping", ref Damping);
        SerializeValue(ar, "wetLevel", ref WetLevel);
        SerializeValue(ar, "enabled", ref Enabled);
    }
}
