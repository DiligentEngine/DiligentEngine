using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A versioned type that can be made to write under an OLD version, so a test can produce the
/// stale payload the reader has to refuse.
///
/// Its body reads both fields unconditionally. There is no migration to model: one supported
/// layout per type, and anything else is refused before a field is touched.
///
/// Hand written, as it is in the Beef, which is what makes it the stand-in for a generated body
/// while the generator is still to come: this IS the shape one emits.
internal sealed class StaleVersionSample : ISerializable
{
    public const ulong StableTypeId = 0xDEC1A5E5;

    /// The version the CODE is at.
    public const uint CurrentVersion = 2;

    public int Width;

    public int Height;

    /// What to WRITE as. A test sets it back to produce a payload from an older build.
    public uint WriteVersion { get; set; } = CurrentVersion;

    public void Serialize(ISerializer ar)
    {
        VersionedPayload.Begin(ar, StableTypeId, WriteVersion);
        ar.BeginObject();

        ar.Key("width");
        Serializing.Serialize(ar, ref Width);
        ar.Key("height");
        Serializing.Serialize(ar, ref Height);

        ar.EndObject();
        VersionedPayload.End(ar);
    }
}
