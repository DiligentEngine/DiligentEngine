using Diligent.Core.Serialization;

namespace Diligent.Engine.Audio;

/// Registration for the audio engine's settings sections (the user's volumes).
///
/// A store LOADS through a registry: an unregistered section is captured verbatim rather than
/// abandoned, so without this call a reload looks like an empty mixer rather than a missing
/// registration.
[SerializableRegistry]
public static partial class AudioEngineSerializables
{
}
