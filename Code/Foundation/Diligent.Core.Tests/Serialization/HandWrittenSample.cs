using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// The opt-out: a type whose stored shape is not its field list.
///
/// Celsius is what gets stored; Fahrenheit is derived and must not be written, or it would be a
/// second copy of the same fact that a hand-edited file could contradict.
internal sealed class HandWrittenSample : ISerializable
{
    public float Celsius;

    public float Fahrenheit => (Celsius * 9.0f / 5.0f) + 32.0f;

    /// Serializing.Serialize is spelled out, as the Beef spelled out its namespace here and in
    /// every generated body: inside a type whose own member is called Serialize, the member wins
    /// over an imported one.
    public void Serialize(ISerializer ar)
    {
        ar.BeginObject();
        ar.Key("celsius");
        Serializing.Serialize(ar, ref Celsius);
        ar.EndObject();
    }
}
