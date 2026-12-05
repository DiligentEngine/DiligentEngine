using System.Collections.Generic;
using Diligent.Core.Serialization;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;

namespace Diligent.Core.Tests;

/// The names a generated body stores its fields under.
///
/// These ARE the format for any text backend, and they have to agree with what a hand-written
/// body writes, which has always been camelCase. Binary ignores keys, so nothing already cooked
/// depends on this, but a text envelope a person opens does.
public class WireKeyTests
{
    /// The first letter is lowered and nothing else is touched, so an inner capital survives: a
    /// field named Id2 stores as "id2", not "id_2" or "ID2".
    [Fact]
    public void AGeneratedKeyIsTheFieldNameWithALowerFirstLetter()
    {
        List<string> keys = CaptureKeys(new SerializableSample());

        // Position is a Float3, whose own body nests x, y and z under the generated key. Both
        // halves are camelCase, which is the point: a text envelope reads the same whoever wrote
        // the body.
        Assert.Equal(
            ["id", "weight", "enabled", "kind", "position", "x", "y", "z", "id2", "name"],
            keys);
    }

    /// And they come out in DECLARATION order, which is the binary format: a reader is
    /// positional, so a reordered field silently reinterprets every one after it.
    [Fact]
    public void TheKeysFollowDeclarationOrder()
    {
        List<string> keys = CaptureKeys(new SerializableSample());
        Assert.Equal("id", keys[0]);
        Assert.Equal("name", keys[^1]);
    }

    /// A derived type writes the BASE's fields first, under the same convention: the base state
    /// is part of what the object is, and a positional reader needs it in one order.
    [Fact]
    public void AnInheritedFieldKeysTheSameWay()
    {
        List<string> keys = CaptureKeys(new InheritedLeaf());
        Assert.Equal(
            [
                "rootId",
                "rootName",
                "middleWeight",
                "leafPosition",
                "x",
                "y",
                "z",
                "leafEnabled",
            ],
            keys);
    }

    /// A list field keys the same way, and the elements inside it carry no keys of their own: an
    /// array is positional.
    [Fact]
    public void AListFieldKeysOnlyItself()
    {
        ListSample sample = new ListSample();
        sample.Counts.Add(1);
        sample.Counts.Add(2);

        List<string> keys = CaptureKeys(sample);
        Assert.Equal(["head", "blob", "counts", "weights", "points", "tail"], keys);
    }

    private static List<string> CaptureKeys(ISerializable value)
    {
        MemoryStream buffer = new MemoryStream();
        KeyRecordingSerializer recorder =
            new KeyRecordingSerializer(buffer, SerializeMode.Write);
        value.Serialize(recorder);
        return recorder.Keys;
    }
}
